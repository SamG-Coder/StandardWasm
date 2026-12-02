import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root, run } from "../../scripts/toolchain.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 372 (#329 lane C): SetTimer, KillTimer and WM_TIMER. The Windows x86 CLR runs the fixture
// against two hidden popups and a thread timer, sleeping several periods between retrievals, so
// each result depends on order and coalescing rather than scheduling jitter. Edge replays the
// operations, including a GetMessageW that suspends until the next timer is due.
const stage = join(root, "demos/stage-372-window-timers");
const evidence = join(root, "artifacts/stage-372-window-timers");
mkdirSync(evidence, { recursive: true });
const oraclePath = join(evidence, "oracle.json");
const runtime = wasm32Runtime();
run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
runOn32BitClr(runtime, join(stage, "Oracle"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath), fixture = readFileSync(oracle.assembly);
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
    const names = ["SavedError", "SetSavedError", "PostWindow", "CurrentWindow", "CurrentMessage", "CurrentWParam",
        "CurrentLParam", "SetCurrent", "Get", "PeekCurrent", "Dispatch", "Set", "Kill"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["SetTimer", "KillTimer", "GetMessageW", "DispatchMessageW"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    return replay(module, tool, oracle, instantiateManagedModule, createWindowState);

    async function replay(module, tool, oracle, instantiateManagedModule, createWindowState) {
        const windows = createWindowState();
        const log = [];
        const handles = { zero: 0, invalid: -99 };
        let threadTimer = 0;
        const procedure = self => (msg, wParam, lParam) => {
            if (msg === 0x113 || msg >= 0x8000) {
                log.push({ window: self, msg, wParam: wParam >>> 0, lParam: lParam | 0 });
                return msg === 0x113 ? 3 : 0;
            }
            throw Error("Unexpected message 0x" + msg.toString(16));
        };
        handles.A = windows.register(0x80000000, procedure("A"));
        handles.B = windows.register(0x80000000, procedure("B"));
        const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
        const get = WebAssembly.promising(guest.Get);
        const handle = target => target === "thread" ? (threadTimer === 0 ? -1 : 0) : handles[target];
        const name = hwnd => hwnd === 0 ? "zero" : ["A", "B"].find(key => handles[key] === hwnd) ?? "unknown";
        const id = value => threadTimer !== 0 && value === threadTimer ? "thread-timer" : value >>> 0;
        const current = () => {
            const msg = guest.CurrentMessage() >>> 0;
            return { target: name(guest.CurrentWindow()), msg,
                wParam: msg === 0x113 ? id(guest.CurrentWParam()) : guest.CurrentWParam() >>> 0, lParam: guest.CurrentLParam() | 0 };
        };
        const results = [];
        for (const op of oracle.operations) {
            switch (op.kind) {
                case "set": {
                    guest.SetSavedError(789);
                    const result = guest.Set(handle(op.target), op.id, op.elapse) >>> 0;
                    const error = guest.SavedError();
                    if (op.target === "zero") threadTimer = result;
                    results.push({ result: op.target === "zero" ? (result === 0 ? 0 : "thread-timer") : result, error });
                    break;
                }
                case "kill": {
                    guest.SetSavedError(789);
                    const result = op.target === "thread" ? guest.Kill(0, threadTimer) : guest.Kill(handle(op.target), op.id);
                    results.push({ result, error: guest.SavedError() });
                    break;
                }
                case "sleep":
                    await new Promise(resolve => setTimeout(resolve, op.milliseconds));
                    results.push(null);
                    break;
                case "post":
                    results.push({ result: guest.PostWindow(handles[op.target], op.msg, op.wParam, 0, 1) });
                    break;
                case "peek": {
                    guest.SetCurrent(-1, 0xffff, 0xffff, -1);
                    const result = guest.PeekCurrent(op.filter === "thread" ? -1 : handles[op.filter], op.minimum, op.maximum, op.flags);
                    results.push({ result, message: current() });
                    break;
                }
                case "get": {
                    guest.SetCurrent(-1, 0xffff, 0xffff, -1);
                    const result = await get(0, 0, 0);
                    results.push({ result, message: current() });
                    break;
                }
                case "dispatch":
                    results.push({ result: guest.Dispatch() });
                    break;
                case "log":
                    results.push(log.splice(0));
                    break;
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
        assert.deepEqual(edge[index], operation.expected ?? null, `Windows parity for operation ${index} (${operation.kind} ${operation.target})`);
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, edge: browser.version(),
        operations: oracle.operations.length
    }, null, 2) + "\n");
    console.log(`Window and thread timers matched ${oracle.operations.length} Windows x86 operations in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
