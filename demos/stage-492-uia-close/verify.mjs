import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";
import { createAccessibilityRegistry } from "../stage-74-executable-entry/accessibility-host.mjs";

// Stage 492 (lane E of #329, decision 0156): UI Automation entries WinForms binds when text changes and when a window closes
// (lane F's interaction capture, #474), for a launch with no UIA clients. The Windows x86 CLR ran a fixed script on an STA
// thread with a hidden STATIC window (recorded in oracle.json; re-record with STANDARDWASM_RECORD_ORACLE=1). Edge compiles the
// same fixture and replays the script through the Stage 74 launch host on a guest window.
const stage = join(root, "demos/stage-492-uia-close");
const evidence = join(root, "artifacts/stage-492-uia-close");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "UiaClose", runtime);
assert.equal(oracle.architecture, "X86");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));
const differences = {};

// Host-only contract, without compiling: a real provider or a live window's host provider is a located error.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const uia = createAccessibilityRegistry();
    // UiaRaiseAutomationPropertyChangedEvent(NULL, ...) is E_INVALIDARG on Windows x86 (recorded probe, decision 0156); its
    // VARIANT-by-value parameters keep it out of the compiled script until the compiler lowers them.
    assert.equal(uia["uiautomationcore!UiaRaiseAutomationPropertyChangedEvent"](state, 0, 30045), 0x80070057 | 0);
    assert.throws(() => uia["uiautomationcore!UiaRaiseAutomationPropertyChangedEvent"](state, 200, 30045), /not modelled/);
    assert.throws(() => uia["uiautomationcore!UiaReturnRawElementProvider"](state, 5, 0, 0, 200), /not modelled/);
    assert.throws(() => uia["uiautomationcore!UiaReturnRawElementProvider"](state, 5, 0, -4, 0), /not modelled/);
    assert.throws(() => uia["uiautomationcore!UiaDisconnectProvider"](state, 200), /not modelled/);
    assert.throws(() => uia["uiautomationcore!UiaHostProviderFromHwnd"](state, 5, 128), /window 5 is not modelled/);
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
    const names = ["ReturnProvider", "DisconnectNull", "HostProvider"];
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
    for (const entry of ["native:UIAutomationCore.dll/UiaReturnRawElementProvider",
        "native:UIAutomationCore.dll/UiaDisconnectProvider", "native:UIAutomationCore.dll/UiaHostProviderFromHwnd"])
        if (!imports.includes(entry)) throw Error("Expected the typed import " + entry);

        const windows = createWindowState();
    const handles = { w1: windows.register(0), zero: 0 };
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
    const results = [];
    for (const { kind, args } of oracle.operations) {
        let value;
        switch (kind) {
            case "returnProvider": value = guest.ReturnProvider(handles[args[0]], Number(args[1])); break;
            case "disconnectNull": value = guest.DisconnectNull(); break;
            case "hostProvider": value = guest.HostProvider(handles[args[0]], Number(args[1])); break;
            default: throw Error(kind);
        }
        results.push({ value, error: 0 });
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
    for (const [index, operation] of oracle.operations.entries()) {
        const known = differences[operation.kind];
        if (known) {
            assert.deepEqual(edge[index], { value: known.edge, error: operation.expected.error },
                `Recorded profile difference for operation ${index} (${operation.kind}): ${known.reason}`);
            assert.notEqual(known.edge, operation.expected.value, operation.kind + " no longer differs from Windows; remove its entry");
            console.log(`  diff ${operation.kind}: Edge ${known.edge}, Windows ${operation.expected.value} (${known.reason})`);
        } else
            assert.deepEqual(edge[index], operation.expected,
                `Windows parity for operation ${index} (${operation.kind} ${operation.args.join(",")})`);
    }
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, os: oracle.os, edge: browser.version(),
        operations: oracle.operations.length
    }, null, 2) + "\n");
    console.log(`UI Automation entries matched ${oracle.operations.length - Object.keys(differences).length} Windows x86 operations in Edge ${browser.version()}; ${Object.keys(differences).length} recorded profile differences.`);
} finally {
    await browser.close();
    await server.close();
}
