import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";
import { createImmRegistry } from "../stage-74-executable-entry/imm-host.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";

// Stage 411 (#354, lane E of #329, decision 0122): IMM32 input contexts on real windows. The Windows
// x86 CLR ran a fixed script of IMM32 calls on two hidden STATIC windows (recorded in oracle.json;
// re-record with STANDARDWASM_RECORD_ORACLE=1). Edge replays the script through the Stage 74 launch
// host on guest windows of the launch's window state. Handles compare by role: windows by name,
// input contexts as ctx1, ctx2, ... in first-seen order.
const stage = join(root, "demos/stage-411-imm-contexts");
const evidence = join(root, "artifacts/stage-411-imm-contexts");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "ImmContexts", runtime);
assert.equal(oracle.architecture, "X86");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

// Host-only contract, without compiling: IME composition and other notifications are diagnosed.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const windows = createWindowState();
    const imm = createImmRegistry({ windows });
    const hwnd = windows.register(0);
    const context = imm["imm32!ImmGetContext"](state, hwnd);
    assert.notEqual(context, 0);
    assert.throws(() => imm["imm32!ImmNotifyIME"](state, context, 0x10, 0, 0), /not modelled/);
    assert.throws(() => imm["imm32!ImmNotifyIME"](state, context, 0x15, 2, 0), /not modelled/);
    // Contexts belong to one launch.
    assert.equal(createImmRegistry({ windows: createWindowState() })["imm32!ImmGetOpenStatus"](state, context), 0);
    assert.equal(state.system, 6);
}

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
    const names = ["SavedError", "SetSavedError", "Get", "Release", "Create", "Destroy", "Associate", "GetOpen", "SetOpen",
        "GetConversion", "SetConversion", "Notify"];
    const records = names.map(name => {
        const bytes = encoder.encode(name), record = new Uint8Array(8 + bytes.length);
        const view = new DataView(record.buffer);
        view.setUint32(0, tool.FindRow(source, upload(bytes)), true);
        view.setUint32(4, bytes.length, true);
        record.set(bytes, 8);
        return record;
    });
    const manifest = new Uint8Array(records.reduce((size, record) => size + record.length, 0));
    let at = 0;
    for (const record of records) { manifest.set(record, at); at += record.length; }
    const capacity = 1 << 22;
    const output = tool.CreateBytes(capacity), diagnostic = tool.CreateDiagnostic();
    const count = tool.CompileBundleDetailed(bundle, upload(manifest), output, diagnostic);
    if (count < 1 || count > capacity)
        throw Error("Fixture compilation " + count + " at " + [0, 1, 2].map(i => tool.ReadDiagnostic(diagnostic, i)));
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const entry of ["ImmGetContext", "ImmAssociateContext", "ImmGetConversionStatus", "ImmNotifyIME"])
        if (!imports.includes("native:IMM32.dll/" + entry)) throw Error("Expected a typed imm32 import for " + entry);

    const windows = createWindowState();
    const handles = { w1: windows.register(0), w2: windows.register(0), zero: 0, bogusWindow: 0x1234 };
    const contexts = { null: 0, bogus: 0x1234 };
    const label = context => {
        if (context === 0) return "null";
        const known = Object.entries(contexts).find(([name, value]) => value === context && name.startsWith("ctx"));
        if (known) return known[0];
        const name = "ctx" + (Object.keys(contexts).filter(key => key.startsWith("ctx")).length + 1);
        contexts[name] = context;
        return name;
    };
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
    const results = [];
    for (const { kind, args } of oracle.operations) {
        const window = i => handles[args[i]], context = i => contexts[args[i]], number = i => Number(args[i]);
        guest.SetSavedError(789);
        let value;
        switch (kind) {
            case "get": value = label(guest.Get(window(0))); break;
            case "release": value = guest.Release(window(0), context(1)); break;
            case "create": value = label(guest.Create()); break;
            case "destroy": value = guest.Destroy(context(0)); break;
            case "associate": value = label(guest.Associate(window(0), context(1))); break;
            case "getOpen": value = guest.GetOpen(context(0)); break;
            case "setOpen": value = guest.SetOpen(context(0), number(1)); break;
            case "getConversion": value = guest.GetConversion(context(0)); break;
            case "setConversion": value = guest.SetConversion(context(0), number(1), number(2)); break;
            case "notify": value = guest.Notify(context(0), number(1), number(2)); break;
            case "destroyWindow": windows.unregister(window(0)); value = 1; break;
            default: throw Error(kind);
        }
        results.push({ value, error: kind === "destroyWindow" ? 0 : guest.SavedError() });
    }
    return results;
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
        assert.deepEqual(edge[index], operation.expected,
            `Windows parity for operation ${index} (${operation.kind} ${operation.args.join(",")})`);
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, os: oracle.os, edge: browser.version(),
        operations: oracle.operations.length
    }, null, 2) + "\n");
    console.log(`IMM32 input contexts matched ${oracle.operations.length} Windows x86 operations in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
