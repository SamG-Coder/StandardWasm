import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 370 (#329 lane C, decision 0107): the thread message pump. The Windows x86 CLR runs the
// fixture against real user32 and two hidden popups, recording every result and the scripted
// window procedure's log. Edge replays the same operations on the same DLL through the Stage 74
// host, with guest windows running the same script.
const stage = join(root, "demos/stage-370-thread-message-pump");
const evidence = join(root, "artifacts/stage-370-thread-message-pump");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "MessagePump", runtime);
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
// The generic native thunk raises CoreLib's EntryPointNotFoundException, so CoreLib is bundled.
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

async function exercise(compilerBytes, images, operations, instantiateManagedModule, createWindowState, threadMessageQueue) {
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
    const names = ["ThreadId", "SavedError", "SetSavedError", "Post", "PostWindow", "CurrentWindow", "CurrentMessage",
        "CurrentWParam", "CurrentLParam", "SetCurrent", "Get", "PeekCurrent", "Translate", "Dispatch", "Send", "SendWords",
        "Quit", "Pump", "PeekDispatch", "SystemError", "SetSystemError", "MissingEntry", "Activate"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["GetMessageW", "TranslateMessage", "DispatchMessageW", "SendMessageW", "PostQuitMessage"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    // Decision 0164: a POINT by value crosses as its two words, so WindowFromPoint compiles to a typed import.
    // The fixture keeps its old name, RejectPointValue, because the recorded Windows oracle is keyed to the
    // fixture's bytes. It isn't run: its result depends on the desktop, and the host doesn't implement it yet.
    const pointStatus = tool.CompileBundleDetailed(bundle, manifest(["RejectPointValue"]), output, diagnostic);
    if (pointStatus < 1 || pointStatus > capacity) throw Error("RejectPointValue compilation " + pointStatus + " at " + location());
    const pointModule = new WebAssembly.Module(Uint8Array.from({ length: pointStatus }, (_, i) => tool.ReadByte(output, i)));
    const pointImport = WebAssembly.Module.imports(pointModule).some(({ module, name }) =>
        module === "native:USER32.dll" && name === "WindowFromPoint");

    const windows = createWindowState();
    const queue = threadMessageQueue(windows);
    const log = [];
    let guest;
    const handles = { zero: 0, thread: -1, invalid: -99 };
    // The oracle's window procedure, line for line.
    const procedure = self => (msg, wParam, lParam) => {
        const other = self === "A" ? "B" : "A";
        const key = msg >= 0x100 && msg <= 0x106;
        if (key || msg >= 0x8000) log.push({ window: self, msg, wParam: wParam >>> 0, lParam: lParam | 0 });
        switch (msg) {
            case 0x8001: return (wParam * 2 + 1) | 0;
            case 0x8002: return guest.Send(handles[other], 0x8001, wParam + 1, 0) + 100;
            case 0x8003: guest.PostWindow(handles[self], 0x8001, wParam, 0, 1); return 7;
            case 0x8004: guest.Quit(wParam | 0); return 0;
            case 0x8005: return guest.PeekDispatch();
            case 0x8006: return guest.SendWords(handles[self], 0x8001, wParam, lParam);
        }
        return 0;
    };
    handles.A = windows.register(0x80000000, procedure("A"));
    handles.B = windows.register(0x80000000, procedure("B"));
    ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
    // Every entry that can reach GetMessageW runs under JSPI.
    const get = WebAssembly.promising(guest.Get), pump = WebAssembly.promising(guest.Pump);
    const name = hwnd => hwnd === 0 ? "zero" : ["A", "B"].find(key => handles[key] === hwnd) ?? "unknown";
    const current = () => ({ target: name(guest.CurrentWindow()), msg: guest.CurrentMessage() >>> 0,
        wParam: guest.CurrentWParam() >>> 0, lParam: guest.CurrentLParam() | 0 });
    const reset = () => guest.SetCurrent(-1, 0xffff, 0xffff, -1);
    const setCurrent = op => { if (op.target !== null) guest.SetCurrent(handles[op.target], op.msg, op.wParam, op.lParam); };
    let ticks = 0;

    const results = [];
    for (const op of operations) {
        switch (op.kind) {
            case "post":
                results.push({ result: guest.PostWindow(handles[op.target], op.msg, op.wParam, op.lParam, 1) });
                break;
            case "post-thread":
                results.push({ result: guest.Post(guest.ThreadId(), op.msg, op.wParam, -100, 1) });
                break;
            case "quit":
                guest.Quit(op.code);
                results.push(null);
                break;
            case "get": {
                guest.SetSavedError(789);
                reset();
                const result = await get(handles[op.filter], op.minimum, op.maximum);
                results.push({ result, error: guest.SavedError(), message: current() });
                break;
            }
            case "peek": {
                reset();
                const result = guest.PeekCurrent(handles[op.filter], op.minimum, op.maximum, op.flags);
                results.push({ result, message: current() });
                break;
            }
            case "translate":
                setCurrent(op);
                results.push({ result: guest.Translate() });
                break;
            case "dispatch": {
                setCurrent(op);
                guest.SetSystemError(789);
                const result = guest.Dispatch();
                results.push({ result, error: guest.SystemError() });
                break;
            }
            case "send": {
                guest.SetSavedError(789);
                guest.SetSystemError(789);
                const result = (op.words ? guest.SendWords : guest.Send)(handles[op.target], op.msg, op.wParam, op.lParam);
                results.push({ result, error: op.words ? guest.SystemError() : guest.SavedError() });
                break;
            }
            case "pump": {
                const result = await pump();
                results.push({ result, message: current() });
                break;
            }
            case "wait": {
                // The queue is empty, so GetMessageW suspends. The page keeps running tasks, and
                // a host-side post (the browser input path) resumes the guest.
                reset();
                const interval = setInterval(() => ticks++, 2);
                setTimeout(() => queue.post(handles[op.target], op.msg, op.wParam, 0), 30);
                const result = await get(0, 0, 0);
                clearInterval(interval);
                results.push({ result, message: current() });
                break;
            }
            case "log":
                results.push(log.splice(0));
                break;
            case "activate": {
                guest.SetSystemError(789);
                const previous = name(guest.Activate(handles[op.target]));
                results.push({ previous, error: guest.SystemError() });
                break;
            }
            default:
                throw Error("Unknown operation " + op.kind);
        }
    }
    let broadcast;
    try {
        guest.Send(0xffff, 0x8001, 0, 0);
    } catch (error) {
        broadcast = String(error.message).includes("HWND_BROADCAST");
    }
    return { results, pointImport, ticks, broadcast, missing: guest.MissingEntry() };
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
    const edge = await page.evaluate(async ({ source, operations, paths }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const { createWindowState } = await import("/launch/window-state.mjs");
        const { threadMessageQueue } = await import("/launch/window-messages.mjs");
        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), operations,
            instantiateManagedModule, createWindowState, threadMessageQueue);
    }, { source: exercise.toString(), operations: oracle.operations, paths: [...assets.keys()] });

    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], operation.expected ?? null, `Windows parity for operation ${index} (${operation.kind})`);
    assert.equal(edge.pointImport, true, "WindowFromPoint(POINT) compiles to a typed user32 import");
    assert.ok(edge.ticks > 0, "the page ran tasks while GetMessageW was suspended");
    assert.equal(edge.broadcast, true, "SendMessageW(HWND_BROADCAST) is a host diagnostic");
    assert.equal(edge.missing, -7, "an unimplemented user32 entry raises EntryPointNotFoundException");
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, edge: browser.version(),
        operations: oracle.operations.length, ticksWhileSuspended: edge.ticks, pointImport: edge.pointImport
    }, null, 2) + "\n");
    console.log(`The message pump matched ${oracle.operations.length} Windows x86 operations in Edge ` +
        `${browser.version()} (${edge.ticks} page tasks ran while GetMessageW waited).`);
} finally {
    await browser.close();
    await server.close();
}
