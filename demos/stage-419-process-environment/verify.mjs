import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";
import { createKernel32Registry, launchEnvironment } from "../stage-74-executable-entry/kernel32-host.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";

// Stage 419 (lane E of #329, decision 0152): the process environment, the system directory and FreeLibrary. The
// Windows x86 CLR ran a fixed script in a child process created with exactly the launch's environment block
// (recorded in oracle.json; re-record with STANDARDWASM_RECORD_ORACLE=1). Edge compiles the same fixture and
// replays the script through the Stage 74 launch host.
const stage = join(root, "demos/stage-419-process-environment");
const evidence = join(root, "artifacts/stage-419-process-environment");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "ProcessEnvironment", runtime);
assert.equal(oracle.architecture, "X86");
// The oracle's child environment is the launch's.
assert.deepEqual(oracle.environment, Object.entries(launchEnvironment).map(([name, value]) => name + "=" + value).sort());
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));
const differences = {};

// Host-only contract, without compiling: every variable named in the block is answered.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const kernel32 = createKernel32Registry({ windows: createWindowState() });
    const view = new DataView(memory.buffer);
    for (const [name, value] of Object.entries(launchEnvironment)) {
        [...name, "\0"].forEach((c, i) => view.setUint16(64 + 2 * i, c === "\0" ? 0 : c.charCodeAt(0), true));
        assert.equal(kernel32["kernel32!GetEnvironmentVariableW"](state, 64, 256, 64), value.length, name);
    }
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
    const names = ["SavedError", "SetSavedError", "Variable", "Expand", "SystemDirectory", "Free"];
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
    for (const entry of ["native:KERNEL32.dll/GetEnvironmentVariableW", "native:KERNEL32.dll/ExpandEnvironmentStringsW",
        "native:KERNEL32.dll/GetSystemDirectoryW", "native:KERNEL32.dll/FreeLibrary"])
        if (!imports.includes(entry)) throw Error("Expected the typed import " + entry);

        const windows = createWindowState();
    const handles = { w1: windows.register(0), zero: 0 };
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
    const results = [];
    for (const { kind, args } of oracle.operations) {
        guest.SetSavedError(789);
        let value;
        switch (kind) {
            case "variable": value = guest.Variable(Number(args[0]), Number(args[1])); break;
            case "expand": value = guest.Expand(Number(args[0]), Number(args[1])); break;
            case "systemDirectory": value = guest.SystemDirectory(Number(args[0])); break;
            case "free": value = guest.Free(Number(args[0])); break;
            default: throw Error(kind);
        }
        results.push({ value, error: guest.SavedError() });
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
    console.log(`Process environment matched ${oracle.operations.length - Object.keys(differences).length} Windows x86 operations in Edge ${browser.version()}; ${Object.keys(differences).length} recorded profile differences.`);
} finally {
    await browser.close();
    await server.close();
}
