import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";
import { createKernel32Registry } from "../stage-74-executable-entry/kernel32-host.mjs";
import { createOleRegistry } from "../stage-74-executable-entry/ole-host.mjs";
import { createShellRegistry } from "../stage-74-executable-entry/shell-host.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";

// Stage 416 (lane E of #329, decision 0142): native entries WinForms startup reaches near Program.Main.
// The Windows x86 CLR ran a fixed script with one processor (DOTNET_PROCESSOR_COUNT=1) on an STA thread
// with a hidden EDIT window (recorded in oracle.json; re-record with STANDARDWASM_RECORD_ORACLE=1). Edge
// compiles the same fixture and replays the script through the Stage 74 launch host on a guest window.
process.env.DOTNET_PROCESSOR_COUNT = "1";
const stage = join(root, "demos/stage-416-startup-entries");
const evidence = join(root, "artifacts/stage-416-startup-entries");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "StartupEntries", runtime);
assert.equal(oracle.architecture, "X86");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
// Thread is referenced through the System.Threading.Thread facade.
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "System.Threading.Thread", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

// Host-only contract, without compiling: the launch's ANSI, OEM and thread code pages are UTF-8, and the
// cases outside the model are located diagnostics rather than answers.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const windows = createWindowState();
    const kernel32 = createKernel32Registry({ windows });
    const utf8 = oracle.operations.find(op => op.kind === "codePage" && op.args[0] === "65001").expected.value;
    for (const alias of [0, 1, 3]) {
        assert.equal(kernel32["kernel32!GetCPInfo"](state, alias, 64), 1);
        const view = new DataView(memory.buffer, 64, 18);
        assert.equal(1 | view.getUint32(0, true) << 4 | view.getUint8(4) << 8, utf8, "code page alias " + alias);
    }
    assert.equal(kernel32["kernel32!GetCPInfo"](state, 2, 64), 0, "CP_MACCP is not installed");
    assert.throws(() => kernel32["qcall!ThreadNative_SetIsBackground"](state, 5, 1), /only its main thread/);
    const ole = createOleRegistry();
    for (const vt of [8, 31, 0x1003, 12])
        assert.throws(() => { new DataView(memory.buffer).setUint16(64, vt, true); ole["ole32!PropVariantClear"](state, 64); },
            /not modelled/, "VARTYPE " + vt);
    const shell = createShellRegistry();
    for (const flags of [0, 1, 0x20, 0x10000001])
        assert.throws(() => shell["shlwapi!SHAutoComplete"](state, 1, flags), /file-system sources/, "flags " + flags);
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
    const names = ["SavedError", "SetSavedError", "ProcessorCount", "Background", "CodePage", "ClearVariant", "ClearNullVariant", "AutoComplete"];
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
    for (const entry of ["native:KERNEL32.dll/GetCPInfo", "native:OLE32.dll/PropVariantClear", "native:SHLWAPI.dll/SHAutoComplete"])
        if (!imports.includes(entry)) throw Error("Expected the typed import " + entry);
    // CoreLib QCalls reached through Environment.ProcessorCount and Thread.IsBackground.
    for (const name of ["Environment_GetProcessorCount", "ThreadNative_GetIsBackground", "ThreadNative_SetIsBackground"])
        if (!imports.some(entry => /^native:qcall/i.test(entry) && entry.endsWith("/" + name)))
            throw Error("Expected the typed QCall import " + name + " among " + imports.filter(entry => entry.startsWith("native:")).join(", "));

        const windows = createWindowState();
    const handles = { e1: windows.register(0), zero: 0 };
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
    const results = [];
    for (const { kind, args } of oracle.operations) {
        guest.SetSavedError(789);
        let value;
        switch (kind) {
            case "processorCount": value = guest.ProcessorCount(); break;
            case "background": value = guest.Background(); break;
            case "codePage": value = guest.CodePage(Number(args[0])); break;
            case "clearVariant": value = guest.ClearVariant(Number(args[0])); break;
            case "clearNull": value = guest.ClearNullVariant(); break;
            case "autoComplete": value = guest.AutoComplete(handles[args[0]], Number(args[1])); break;
            case "destroyWindow": windows.unregister(handles[args[0]]); value = 1; break;
            default: throw Error(kind);
        }
        results.push({ value, error: kind === "codePage" ? guest.SavedError() : 0 });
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
    console.log(`Startup entries matched ${oracle.operations.length} Windows x86 operations in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
