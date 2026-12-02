import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 446 (#329 lane C3, decision 0147): WaitMessage, MsgWaitForMultipleObjectsEx and
// GetQueueStatus. The Windows x86 CLR runs the fixture against two hidden popups, kernel events and
// 100 ms timers. Every wait is bounded by new input, a timeout or a timer. Edge replays the
// operations; the waits that block suspend the guest through JSPI (decision 0026).
const stage = join(root, "demos/stage-446-message-waits");
const evidence = join(root, "artifacts/stage-446-message-waits");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "MessageWaits", runtime);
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
    const names = ["SavedError", "SetSavedError", "PostWindow", "Post", "ThreadId", "CurrentWindow", "CurrentMessage",
        "SetCurrent", "PeekCurrent", "Set", "Kill", "WaitForMessage", "WaitForInput", "QueueStatus", "CreateWaitEvent",
        "SignalWaitEvent", "CloseWaitEvent"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["WaitMessage", "MsgWaitForMultipleObjectsEx", "GetQueueStatus"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    return replay(module, tool, oracle, instantiateManagedModule, createWindowState);

    async function replay(module, tool, oracle, instantiateManagedModule, createWindowState) {
        const windows = createWindowState();
        const handles = { zero: 0 };
        const events = {};
        handles.A = windows.register(0x80000000, () => 0);
        handles.B = windows.register(0x80000000, () => 0);
        const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
        const waitForMessage = WebAssembly.promising(guest.WaitForMessage);
        const waitForInput = WebAssembly.promising(guest.WaitForInput);
        const name = hwnd => hwnd === 0 ? "zero" : ["A", "B"].find(key => handles[key] === hwnd) ?? "unknown";
        const eventHandle = key => key === "invalid" ? 0x7fff0000 : events[key];
        const results = [];
        for (const op of oracle.operations) {
            switch (op.kind) {
                case "drain":
                    while (guest.PeekCurrent(0, 0, 0, 1) !== 0) { }
                    results.push(null);
                    break;
                case "post":
                    results.push({ result: guest.PostWindow(handles[op.target], op.msg, 0, 0, 1) });
                    break;
                case "thread-post":
                    results.push({ result: guest.Post(guest.ThreadId(), op.msg, 0, 0, 1) });
                    break;
                case "peek": {
                    guest.SetCurrent(-1, 0xffff, 0xffff, -1);
                    const result = guest.PeekCurrent(handles[op.filter], op.minimum, op.maximum, op.flags);
                    results.push({ result, message: { target: name(guest.CurrentWindow()), msg: guest.CurrentMessage() >>> 0 } });
                    break;
                }
                case "status":
                    results.push({ result: guest.QueueStatus(op.flags) >>> 0 });
                    break;
                case "wait-input": {
                    const [first, second] = [op.handles[0], op.handles[1]].map(key => key === undefined ? 0 : eventHandle(key));
                    guest.SetSavedError(789);
                    const start = performance.now();
                    const result = (await waitForInput(op.count, first, second, op.timeout, op.mask, op.flags)) >>> 0;
                    const waited = performance.now() - start >= 50;
                    results.push({ result, error: guest.SavedError(), waited });
                    break;
                }
                case "wait-message": {
                    guest.SetSavedError(789);
                    const start = performance.now();
                    const result = await waitForMessage();
                    const waited = performance.now() - start >= 50;
                    results.push({ result, error: guest.SavedError(), waited });
                    break;
                }
                case "set":
                    results.push({ result: guest.Set(handles[op.target], op.id, op.elapse) >>> 0 });
                    break;
                case "kill":
                    results.push({ result: guest.Kill(handles[op.target], op.id) });
                    break;
                case "event":
                    events[op.name] = guest.CreateWaitEvent(op.manual, op.initial);
                    results.push({ created: events[op.name] !== 0 });
                    break;
                case "signal":
                    results.push({ result: guest.SignalWaitEvent(events[op.name]) });
                    break;
                case "close":
                    results.push({ result: guest.CloseWaitEvent(events[op.name]) });
                    delete events[op.name];
                    break;
                default:
                    throw Error("Unknown operation " + op.kind);
            }
        }
        return results;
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
        assert.deepEqual(edge[index], operation.expected ?? null, `Windows parity for operation ${index} (${JSON.stringify({ ...operation, expected: undefined })})`);
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, edge: browser.version(),
        operations: oracle.operations.length
    }, null, 2) + "\n");
    console.log(`Message waits matched ${oracle.operations.length} Windows x86 operations in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
