import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 449 (#329 lane C3): owned windows. The Windows x86 CLR creates, restacks, re-owns and destroys
// hidden owned windows through the fixture; Edge replays every operation with the same fixture
// creating guest windows through CreateWindowExW. The replay's window procedure is a host library
// procedure that logs what the oracle's logs and returns the guest's DefWindowProcW, as the oracle's
// procedure does. Child K is registered by the host (guest CreateWindowExW of child windows is not
// implemented), so its own creation messages are not compared.
const stage = join(root, "demos/stage-449-owned-windows");
const evidence = join(root, "artifacts/stage-449-owned-windows");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "OwnedWindows", runtime);
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
// The typed native thunks raise CoreLib exceptions, so CoreLib is bundled.
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

async function exercise(compilerBytes, images, oracle, instantiateManagedModule, createWindowState) {
    const { instance: { exports: tool } } = await WebAssembly.instantiate(compilerBytes);
    const encoder = new TextEncoder();
    function upload(bytes) {
        const target = tool.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) tool.SetByte(target, i, bytes[i]);
        return target;
    }
    const packed = new Uint8Array(images.reduce((size, image) => size + 4 + image.length, 0));
    let offset = 0;
    for (const image of images) {
        new DataView(packed.buffer).setUint32(offset, image.length, true);
        packed.set(image, offset + 4);
        offset += 4 + image.length;
    }
    const bundle = upload(packed), source = upload(images[0]);
    const row = name => tool.FindRow(source, upload(encoder.encode(name)));
    function manifest(names) {
        const parts = names.map(name => {
            const bytes = encoder.encode(name), record = new Uint8Array(8 + bytes.length);
            const view = new DataView(record.buffer);
            view.setUint32(0, row(name), true);
            view.setUint32(4, bytes.length, true);
            record.set(bytes, 8);
            return record;
        });
        const all = new Uint8Array(parts.reduce((size, part) => size + part.length, 0));
        let at = 0;
        for (const part of parts) { all.set(part, at); at += part.length; }
        return upload(all);
    }
    const capacity = 1 << 22;
    const output = tool.CreateBytes(capacity), diagnostic = tool.CreateDiagnostic();
    const location = () => [0, 1, 2].map(index => tool.ReadDiagnostic(diagnostic, index));
    const names = ["OwnedError", "SetOwnedError", "RegisterOwnedClass", "CreateOwned", "DestroyOwned", "RelatedOwned", "ParentOf",
        "OwnerLong", "SetOwnerLong", "ActivateOwned", "EnableOwned", "DefaultOwned"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["GetWindow", "GetParent", "DestroyWindow", "DefWindowProcW"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    return replay(module, tool, oracle, instantiateManagedModule, createWindowState);

    async function replay(module, tool, oracle, instantiateManagedModule, createWindowState) {
        const windows = createWindowState();
        const handles = {};
        const log = [];
        let guest, memory, procedure, pending = null;
        const name = hwnd => (hwnd >>> 0) === 0 ? "zero" : Object.keys(handles).find(key => handles[key] === (hwnd >>> 0)) ?? "other";
        // The oracle's procedure: log, then DefWindowProcW.
        function windowProcedure(hwnd, msg, wParam, lParam) {
            let self = name(hwnd);
            if (self === "other" && pending) self = pending;
            const view = () => new DataView(memory.buffer);
            if (msg === 0x81 || msg === 0x01) log.push({ window: self, msg, hwndParent: name(view().getUint32((lParam >>> 0) + 12, true)) });
            else if (msg === 0x02 || msg === 0x82) log.push({ window: self, msg });
            else if (msg === 0x46 || msg === 0x47)
                log.push({ window: self, msg, insertAfter: name(view().getUint32((lParam >>> 0) + 4, true)), flags: view().getInt32((lParam >>> 0) + 24, true) });
            else if (msg === 0x210) log.push({ window: self, msg, wParam: wParam | 0, child: name(lParam) });
            return guest.DefaultOwned(hwnd, msg, wParam, lParam);
        }
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows, undefined, {
            configureNativeLibraries(registry) {
                memory = registry.memory;
                registry.registerLibrary("stage449", new Map([["Procedure", {
                    signature: "stdcall:i32(p32,u32,u32,i32)",
                    invoke: windowProcedure
                }]]));
                procedure = registry.getProcAddress(registry.loadLibrary("stage449"), "Procedure");
            }
        }));
        const registration = memory.grow(1) * 65536, className = registration + 64;
        const text = "StandardWasmStage449";
        const view = new DataView(memory.buffer);
        for (let i = 0; i < text.length; i++) view.setUint16(className + 2 * i, text.charCodeAt(i), true);
        [0, procedure, 0, 0, 1, 0, 0, 0, 0, className].forEach((value, i) => view.setInt32(registration + 4 * i, value, true));
        const atom = guest.RegisterOwnedClass(registration);
        if (atom === 0) throw Error("RegisterClassW failed in the replay");
        const handle = key => key === "zero" ? 0 : key === "invalid" ? -99 : handles[key] ?? -98;
        const live = () => Object.keys(handles).filter(key => key !== "K");
        const results = [], topBefore = [];
        for (const [index, op] of oracle.operations.entries()) {
            log.length = 0;
            try {
            switch (op.kind) {
                case "create": {
                    if (op.name === "K") {
                        // A hidden child of O, registered by the host.
                        handles.K = windows.register(op.style | 0, (msg, wParam, lParam) => windowProcedure(handles.K, msg, wParam, lParam),
                            { parent: handles[op.parent] });
                        const rect = [op.x, op.y, op.x + op.width, op.y + op.height];
                        windows.setWindowGeometry(handles.K, rect, rect);
                        results.push({ created: true, error: 0, messages: null });
                        break;
                    }
                    guest.SetOwnedError(789);
                    pending = op.name;
                    const hwnd = guest.CreateOwned(0, atom, op.style | 0, op.x, op.y, op.width, op.height, handle(op.parent), 1) >>> 0;
                    pending = null;
                    const error = guest.OwnedError();
                    if (hwnd !== 0) handles[op.name] = hwnd;
                    results.push({ created: hwnd !== 0, error: hwnd !== 0 ? 0 : error, messages: log.splice(0) });
                    break;
                }
                case "relation": {
                    const hwnd = handle(op.name);
                    guest.SetOwnedError(789);
                    const owner = name(guest.RelatedOwned(hwnd, 4));
                    const parent = name(guest.ParentOf(hwnd));
                    guest.SetOwnedError(789);
                    const parentLong = name(guest.OwnerLong(hwnd, -8));
                    const parentLongError = guest.OwnedError();
                    const popup = name(guest.RelatedOwned(hwnd, 6));
                    results.push({ owner, parent, parentLong, parentLongError, popup });
                    break;
                }
                case "related":
                    guest.SetOwnedError(789);
                    results.push({ result: name(guest.RelatedOwned(handle(op.name), op.command)), error: guest.OwnedError() });
                    break;
                case "neighbors": {
                    const next = {};
                    for (const key of live().sort()) next[key] = name(guest.RelatedOwned(handles[key], 2));
                    results.push({ next });
                    break;
                }
                case "activate": {
                    topBefore.push(name(windows.zOrder()[0] ?? 0));
                    const previous = name(guest.ActivateOwned(handle(op.name)));
                    results.push({ previous, messages: log.splice(0) });
                    break;
                }
                case "enable":
                    results.push({ result: guest.EnableOwned(handle(op.name), op.enable) });
                    break;
                case "set-owner": {
                    guest.SetOwnedError(789);
                    const previous = name(guest.SetOwnerLong(handle(op.name), -8, handle(op.owner)));
                    results.push({ previous, error: guest.OwnedError(), messages: log.splice(0) });
                    break;
                }
                case "destroy": {
                    const result = guest.DestroyOwned(handle(op.name));
                    results.push({ result, messages: log.splice(0) });
                    for (const key of Object.keys(handles)) if (!windows.hasWindow(handles[key])) delete handles[key];
                    break;
                }
                case "alive":
                    results.push({ windows: Object.keys(handles).sort() });
                    break;
                default: throw Error("Unknown operation " + op.kind);
            }
            } catch (error) {
                throw Error(`Operation ${index} (${op.kind} ${op.name ?? ""}) failed: ${error?.message ?? error}`);
            }
        }
        return { results, topBefore };
    }
}

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const assets = new Map([["/fixture.dll", fixture], ...companions.map((bytes, i) => ["/companion-" + i + ".dll", bytes])]);
    await page.route("**/*.dll", route => {
        const bytes = assets.get(new URL(route.request().url()).pathname);
        return bytes ? route.fulfill({ body: bytes, contentType: "application/octet-stream" }) : route.continue();
    });
    await page.goto(server.url);
    const edge = await page.evaluate(async ({ source, oracle, paths }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const { createWindowState } = await import("/launch/window-state.mjs");

        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), oracle, instantiateManagedModule, createWindowState);
    }, { source: exercise.toString(), oracle, paths: [...assets.keys()] });
    // Differences that come only from other applications' windows, which a browser page has none of,
    // each counted:
    // - Windows' top-level chains continue into them ("other"); the launch's chains end (NULL).
    // - WM_WINDOWPOS*'s hwndInsertAfter for the top of the z-order names the last topmost window,
    //   another application's ("other"); the launch has no topmost windows, so the top is 0.
    // - An activated window that is already the launch's topmost still rose above another
    //   application's window on Windows (WM_WINDOWPOSCHANGED); in the launch it does not move.
    // Every insert-after that names one of the app's own windows is compared exactly.
    // Separately, child K: the oracle creates it with CreateWindowExW, which sends K's WM_NCCREATE and
    // WM_CREATE and O's WM_PARENTNOTIFY. The host diagnoses guest CreateWindowExW of child windows, so
    // the replay registers K from the host and those creation messages do not exist; they are counted.
    let foreign = 0, hostChildMessages = 0;
    const activations = [];
    oracle.operations.forEach((operation, index) => { if (operation.kind === "activate") activations.push(index); });
    const expectedFor = (operation, index) => {
        const expected = structuredClone(operation.expected);
        if (operation.kind === "neighbors")
            for (const key of Object.keys(expected.next)) if (expected.next[key] === "other") { expected.next[key] = "zero"; foreign++; }
        if (operation.kind === "create" && operation.name === "K") {
            hostChildMessages += expected.messages.length;
            expected.messages = null;
        }
        if (expected.messages) {
            const alreadyTop = operation.kind === "activate" && edge.topBefore[activations.indexOf(index)] === operation.name;
            expected.messages = expected.messages.filter(message => {
                const dropped = alreadyTop && message.msg === 0x47 && message.window === operation.name;
                if (dropped) foreign++;
                return !dropped;
            }).map(message => {
                if ((message.msg === 0x46 || message.msg === 0x47) && message.insertAfter === "other") {
                    foreign++;
                    return { ...message, insertAfter: "zero" };
                }
                return message;
            });
        }
        return expected;
    };
    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], expectedFor(operation, index),
            `Windows parity for operation ${index} (${JSON.stringify({ ...operation, expected: undefined })})`);
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, edge: browser.version(),
        operations: oracle.operations.length
    }, null, 2) + "\n");
    console.log(`Owned windows matched ${oracle.operations.length} Windows x86 operations in Edge ${browser.version()} (${foreign} values name other applications' windows; ${hostChildMessages} creation messages of host-registered child K).`);
} finally {
    await browser.close();
    await server.close();
}
