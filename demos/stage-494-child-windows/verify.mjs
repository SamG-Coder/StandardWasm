import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 494 (#329 lane C3): child windows of a guest-registered class. The Windows x86 CLR creates,
// describes, positions, restacks and destroys hidden child windows through the fixture; Edge replays
// every operation with the guest creating them through CreateWindowExW. The replay's window procedure
// is a host library procedure that calls the guest's DefWindowProcW and logs every message as the
// oracle's procedure does, after the default returns, so nested messages come first.
const stage = join(root, "demos/stage-494-child-windows");
const evidence = join(root, "artifacts/stage-494-child-windows");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "ChildWindows", runtime);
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
    const names = ["ChildError", "SetChildError", "RegisterChildClass", "CreateChild", "DestroyChild", "RelatedChild", "ParentOfChild",
        "ChildLong", "ChildVisible", "PlaceChild", "DefaultChild", "ReadWindowRect", "ReadClientRect", "RectWord"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["GetWindow", "GetParent", "DestroyWindow", "SetWindowPos", "DefWindowProcW"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    return replay(module, tool, oracle, instantiateManagedModule, createWindowState);

    async function replay(module, tool, oracle, instantiateManagedModule, createWindowState) {
        const windows = createWindowState();
        const handles = {};
        const log = [];
        let guest, memory, procedure, pending = null;
        const name = hwnd => (hwnd >>> 0) === 0 ? "zero" : Object.keys(handles).find(key => handles[key] === (hwnd >>> 0)) ?? "other";
        const ints = (at, count) => Array.from({ length: count }, (_, i) => new DataView(memory.buffer).getInt32((at >>> 0) + 4 * i, true));
        // The oracle's procedure: DefWindowProcW, then log the message with the structures it points to.
        function windowProcedure(hwnd, msg, wParam, lParam) {
            let self = name(hwnd);
            if (self === "other" && pending) self = pending;
            if (msg === 0x3d) return guest.DefaultChild(hwnd, msg, wParam, lParam);
            let detail = null, before = null;
            switch (msg) {
                case 0x81: case 0x01: {
                    const [, , id, parent, cy, cx, y, x, style, , , exStyle] = ints(lParam, 12);
                    detail = { id, hwndParent: name(parent), cy, cx, y, x, style, exStyle };
                    break;
                }
                case 0x83:
                    if (wParam === 0) before = ints(lParam, 4);
                    else detail = "valid";
                    break;
                case 0x46: case 0x47: {
                    const [, insertAfter, x, y, cx, cy, flags] = ints(lParam, 7);
                    detail = { insertAfter: name(insertAfter), x, y, cx, cy, flags };
                    break;
                }
                case 0x210:
                    detail = { message: wParam & 0xffff, id: wParam >>> 16, child: name(lParam) };
                    break;
                case 0x05: case 0x03: case 0x18:
                    detail = { wParam: wParam | 0, lParam: lParam | 0 };
                    break;
            }
            const result = guest.DefaultChild(hwnd, msg, wParam, lParam);
            if (before) detail = { before, after: ints(lParam, 4) };
            log.push({ window: self, msg, detail, result: result | 0 });
            return result;
        }
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows, undefined, {
            configureNativeLibraries(registry) {
                memory = registry.memory;
                registry.registerLibrary("stage494", new Map([["Procedure", {
                    signature: "stdcall:i32(p32,u32,u32,i32)",
                    invoke: windowProcedure
                }]]));
                procedure = registry.getProcAddress(registry.loadLibrary("stage494"), "Procedure");
            }
        }));
        const registration = memory.grow(1) * 65536, className = registration + 64;
        const text = "StandardWasmStage494";
        const view = new DataView(memory.buffer);
        for (let i = 0; i < text.length; i++) view.setUint16(className + 2 * i, text.charCodeAt(i), true);
        [0, procedure, 0, 0, 1, 0, 0, 0, 0, className].forEach((value, i) => view.setInt32(registration + 4 * i, value, true));
        const atom = guest.RegisterChildClass(registration);
        if (atom === 0) throw Error("RegisterClassW failed in the replay");
        const handle = key => key === "zero" ? 0 : key === "invalid" ? -99 : key === "bottom" ? 1 : handles[key] ?? -98;
        const rect = () => [0, 1, 2, 3].map(i => guest.RectWord(i));
        const results = [];
        for (const [index, op] of oracle.operations.entries()) {
            log.length = 0;
            try {
                switch (op.kind) {
                    case "create": {
                        guest.SetChildError(789);
                        pending = op.name;
                        const hwnd = guest.CreateChild(op.exStyle, atom, op.style, op.x, op.y, op.width, op.height, handle(op.parent), op.id, 1) >>> 0;
                        pending = null;
                        const error = guest.ChildError();
                        if (hwnd !== 0) handles[op.name] = hwnd;
                        results.push({ created: hwnd !== 0, error: hwnd !== 0 ? 0 : error, messages: log.splice(0) });
                        break;
                    }
                    case "describe": {
                        const hwnd = handles[op.name];
                        guest.ReadWindowRect(hwnd);
                        const window = rect();
                        guest.ReadClientRect(hwnd);
                        const client = rect();
                        results.push({ style: guest.ChildLong(hwnd, -16) | 0, exStyle: guest.ChildLong(hwnd, -20) | 0, id: guest.ChildLong(hwnd, -12) | 0,
                            parentLong: name(guest.ChildLong(hwnd, -8)), parent: name(guest.ParentOfChild(hwnd)), visible: guest.ChildVisible(hwnd),
                            window, client });
                        break;
                    }
                    case "chain": {
                        const order = [];
                        for (let child = guest.RelatedChild(handles[op.parent], 5) >>> 0; child !== 0 && order.length < 20; child = guest.RelatedChild(child, 2) >>> 0)
                            order.push(name(child));
                        const last = order.length === 0 ? "zero" : name(guest.RelatedChild(handles[order[0]], 1));
                        results.push({ order, last });
                        break;
                    }
                    case "place": {
                        guest.SetChildError(789);
                        const result = guest.PlaceChild(handles[op.name], handle(op.after), op.x, op.y, op.width, op.height, op.flags);
                        results.push({ result, error: guest.ChildError(), messages: log.splice(0) });
                        break;
                    }
                    case "destroy": {
                        const result = guest.DestroyChild(handles[op.name]);
                        results.push({ result, messages: log.splice(0) });
                        for (const key of Object.keys(handles)) if (!windows.hasWindow(handles[key])) delete handles[key];
                        break;
                    }
                    default: throw Error("Unknown operation " + op.kind);
                }
            } catch (error) {
                throw Error(`Operation ${index} (${op.kind} ${op.name ?? op.parent ?? ""}) failed: ${error?.message ?? error}`);
            }
        }
        return { results };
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
    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], operation.expected,
            `Windows parity for operation ${index} (${JSON.stringify({ ...operation, expected: undefined })})`);
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, edge: browser.version(),
        operations: oracle.operations.length
    }, null, 2) + "\n");
    console.log(`Child windows matched ${oracle.operations.length} Windows x86 operations, every message of every window, in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
