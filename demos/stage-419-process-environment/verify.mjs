import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { createKernel32Registry, launchEnvironment } from "../stage-74-executable-entry/kernel32-host.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";
import { withLaunchPage } from "../../scripts/launch-page.mjs";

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
    const names = ["SavedError", "SetSavedError", "Variable", "Expand", "SystemDirectory", "Free"];
    const { tool, module } = await compileFixtureBundle(compilerBytes, images, names);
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

const assets = new Map([["/fixture.dll", fixture], ...companions.map((bytes, i) => ["/companion-" + i + ".dll", bytes])]);
await withLaunchPage(compilerPath, assets, async (page, browser) => {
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
});
