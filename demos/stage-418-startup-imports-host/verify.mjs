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
import { createAccessibilityRegistry } from "../stage-74-executable-entry/accessibility-host.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";

// Stage 418 (lane E of #329, decision 0147): native entries the unchanged WinForms reference app binds before its
// first idle (lane F's Stage 401 capture). The Windows x86 CLR ran a fixed script on an STA thread with a hidden
// STATIC window (recorded in oracle.json; re-record with STANDARDWASM_RECORD_ORACLE=1). Edge compiles the same
// fixture and replays the script through the Stage 74 launch host on a guest window.
const stage = join(root, "demos/stage-418-startup-imports-host");
const evidence = join(root, "artifacts/stage-418-startup-imports-host");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "StartupImports", runtime);
assert.equal(oracle.architecture, "X86");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

// Located profile differences: each must give exactly this launch value, and Windows a different one.
const differences = {
    // Windows' lpReserved points at a process-lifetime string; a launch has none, so it is null (bit 0x100000).
    startupInfo: { edge: 0x700044, reason: "lpReserved is null in a launch" },
    // System components often listen for UI Automation on Windows; no assistive client listens in a launch.
    clientsListening: { edge: 0, reason: "no UI Automation client listens in a launch" },
};

// Host-only contract, without compiling: inputs outside the recorded ones are located diagnostics.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const view = new DataView(memory.buffer);
    new Uint8Array(memory.buffer, 64, 16).fill(0x11);
    const ole = createOleRegistry();
    assert.throws(() => ole["ole32!CoCreateInstance"](state, 64, 0, 1, 96, 128), /CLSID \{11111111-1111-1111-1111-111111111111\} is not modelled/);
    assert.throws(() => ole["oleaut32!LoadRegTypeLib"](state, 64, 2, 0, 0, 128), /library \{11111111-.*\} 2\.0 is not modelled/);
    const accessibility = createAccessibilityRegistry();
    assert.throws(() => accessibility["oleacc!CreateStdAccessibleObject"](state, 5, -4, 96, 128), /window 5 is not modelled/);
    assert.throws(() => accessibility["oleacc!LresultFromObject"](state, 96, 0, 200), /not modelled/);
    assert.throws(() => accessibility["uiautomationcore!UiaRaiseAutomationEvent"](state, 200, 20005), /not modelled/);
    const kernel32 = createKernel32Registry({ windows: createWindowState() });
    view.setUint32(256, 0xcccccccc, true);
    kernel32["kernel32!GetStartupInfoW"](state, 256);
    assert.equal(view.getUint32(256, true), 68);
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
    const names = ["SavedError", "SetSavedError", "ConsoleCtrlHandler", "StartupInfo", "CreateInstance", "RegTypeLib", "StdAccessible",
        "LresultOfNull", "ClientsListening", "RaiseOnNull"];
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
    for (const entry of ["native:KERNEL32.dll/SetConsoleCtrlHandler", "native:KERNEL32.dll/GetStartupInfoW", "native:OLE32.dll/CoCreateInstance",
        "native:OLEAUT32.dll/LoadRegTypeLib", "native:OLEACC.dll/CreateStdAccessibleObject", "native:OLEACC.dll/LresultFromObject",
        "native:UIAutomationCore.dll/UiaClientsAreListening", "native:UIAutomationCore.dll/UiaRaiseAutomationEvent"])
        if (!imports.includes(entry)) throw Error("Expected the typed import " + entry);

        const windows = createWindowState();
    const handles = { w1: windows.register(0), zero: 0 };
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
    const results = [];
    for (const { kind, args } of oracle.operations) {
        guest.SetSavedError(789);
        let value;
        switch (kind) {
            case "ctrlHandler": value = guest.ConsoleCtrlHandler(Number(args[0]), Number(args[1])); break;
            case "startupInfo": value = guest.StartupInfo(); break;
            case "createInstance": value = guest.CreateInstance(Number(args[0]), Number(args[1])); break;
            case "regTypeLib": value = guest.RegTypeLib(Number(args[0]), Number(args[1])); break;
            case "stdAccessible": value = guest.StdAccessible(handles[args[0]], Number(args[1])); break;
            case "lresultOfNull": value = guest.LresultOfNull(); break;
            case "clientsListening": value = guest.ClientsListening(); break;
            case "raiseOnNull": value = guest.RaiseOnNull(); break;
            default: throw Error(kind);
        }
        results.push({ value, error: kind === "ctrlHandler" ? guest.SavedError() : 0 });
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
    console.log(`Startup imports matched ${oracle.operations.length - Object.keys(differences).length} Windows x86 operations in Edge ${browser.version()}; ${Object.keys(differences).length} recorded profile differences.`);
} finally {
    await browser.close();
    await server.close();
}
