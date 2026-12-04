import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { createRuntimeHashHost } from "../../scripts/runtime-hash-host.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Stage 815 (#329 lane A, decision 0228, #232 row #253: Activator.CreateInstance(Type, bool, bool) @0xC). Activation
// from a Type descriptor: public and non-public parameterless constructors, closed generics, GetType() descriptors and
// TargetInvocationException around a constructor's exception. The x86 CLR runs the same DLL; Node and Edge must match,
// compiled as a trapping build. Value kernels, MissingMethodException with the CLR's message included, must not fire a
// trap; Trap* kernels (a boxed default, or a class only GetType() names) must trap with the named check trap.
const stage = join(root, "demos", "stage-815-runtime-activation");
const compiler = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compiler)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "runtime-activation");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "RuntimeActivation.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const files = [compiler, ...oracle.files].map(path => readFileSync(path));

async function runCases(compiler, images, cases, hostSource) {
    // Decision 0162: RuntimeHelpers.GetHashCode (and Object.GetHashCode) on an array uses the host's identity hashes.
    const hashHost = typeof hostSource === "string" ? (0, eval)("(" + hostSource + ")") : hostSource;
    const { instance: { exports: build } } = await WebAssembly.instantiate(compiler);
    const capacity = 1 << 22;
    const output = build.CreateBytes(capacity);
    const location = build.CreateDiagnostic();
    function upload(bytes) {
        const array = build.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) build.SetByte(array, i, bytes[i]);
        return array;
    }
    const parts = images.map(image => new Uint8Array(image));
    const packed = new Uint8Array(parts.reduce((size, part) => size + 4 + part.length, 0));
    let offset = 0;
    for (const part of parts) {
        new DataView(packed.buffer).setUint32(offset, part.length, true);
        packed.set(part, offset + 4);
        offset += 4 + part.length;
    }
    const bundle = upload(packed);
    const results = [];
    for (const test of cases) {
        const bytes = new Uint8Array(11);
        new DataView(bytes.buffer).setUint32(0, test.row, true);
        bytes[4] = 3;
        bytes.set([0x72, 0x75, 0x6e], 8);
        // A trapping build (decision 0180), as WinForms is built: the first CreateInstance site registers the check trap.
        const status = build.CompileBundleTrapping(bundle, upload(bytes), output, location,
            build.CreateTrapWarnings(4096), build.CreateBytes(1 << 20));
        if (test.rejected) {
            if (status !== -2) throw Error(test.name + " must be diagnosed (-2) but returned " + status);
            results.push({ name: test.name, value: "diagnosed" });
            continue;
        }
        if (status < 1 || status > capacity)
            throw Error(test.name + " returned " + status + " at " + [0, 1, 2].map(i => build.ReadDiagnostic(location, i)));
        const code = Uint8Array.from({ length: status }, (_, i) => build.ReadByte(output, i));
        const module = await WebAssembly.compile(code);
        // A module that needs linear memory imports it; nothing else may be imported.
        const imports = {};
        const hashes = hashHost();
        const monitorDepth = new WeakMap();
        const memory = new WebAssembly.Memory({ initial: 1 });
        for (const entry of WebAssembly.Module.imports(module)) {
            if (entry.module === "standardwasm:runtime" && entry.kind === "function" &&
                (entry.name === "identityHash" || entry.name === "identityHashPeek" || entry.name === "stringHashSeed")) {
                (imports[entry.module] ??= {})[entry.name] = hashes[entry.name];
                continue;
            }
            // Array.IndexOf's primitive paths reach CoreLib QCalls (native:QCall!Buffer_MemMove); the object[] path
            // never calls them, so calling one fails the stage.
            if (entry.kind === "function" && (entry.module.startsWith("native:") || entry.module === "standardwasm:native")) {
                (imports[entry.module] ??= {})[entry.name] = () => { throw Error(test.name + " called " + entry.module + "!" + entry.name); };
                continue;
            }
            // A lock in the closure: the stage-74 host's one-thread monitor (createMonitorHost), as Stage 758 uses it.
            if (entry.module === "standardwasm:threading" && entry.name === "changeMonitorDepth" && entry.kind === "function") {
                (imports[entry.module] ??= {}).changeMonitorDepth = (target, delta) => {
                    const current = monitorDepth.get(target) ?? 0;
                    if (delta === 0) return current > 0 ? 1 : 0;
                    if (delta === 2) throw Error("Monitor.Wait needs another thread");
                    if (delta === -1 && current === 0) return 0;
                    const next = current + delta;
                    if (next === 0) monitorDepth.delete(target); else monitorDepth.set(target, next);
                    return 1;
                };
                continue;
            }
            // Other host functions in the closure are never called here; calling one fails the stage.
            if (entry.kind === "function") {
                (imports[entry.module] ??= {})[entry.name] = () => { throw Error(test.name + " called " + entry.module + "!" + entry.name); };
                continue;
            }
            if (entry.kind !== "memory") throw Error(test.name + " imports " + entry.module + "!" + entry.name);
            (imports[entry.module] ??= {})[entry.name] = memory;
        }
        const instance = await WebAssembly.instantiate(module, imports);
        let value;
        if (test.trapped) {
            let message = "";
            try { instance.exports.run(); } catch (error) { message = error.message; }
            const trap = instance.exports["\0trapMethod"]?.value ?? 0;
            if (!message || trap === 0) throw Error(test.name + " must trap with a named check trap (" + (message || "it returned") + ", trap " + trap + ")");
            results.push({ name: test.name, value: "trapped" });
            continue;
        }
        try { value = String(instance.exports.run()); }
        catch (error) { throw Error(test.name + " trapped: " + error.message + " (trap " + (instance.exports["\0trapMethod"]?.value ?? 0) + ")"); }
        if ((instance.exports["\0trapMethod"]?.value ?? 0) !== 0) throw Error(test.name + " fired a trap");
        if (value !== test.expected) throw Error(test.name + " returned " + value + ", the CLR " + test.expected);
        results.push({ name: test.name, value });
    }
    return results;
}

const node = await runCases(files[0], files.slice(1), oracle.cases, createRuntimeHashHost);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    await page.route("http://127.0.0.1/**", route => {
        const path = new URL(route.request().url()).pathname;
        if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
        return route.fulfill({ contentType: "application/octet-stream", body: files[Number(path.slice(1))] });
    });
    await page.goto("http://127.0.0.1/");
    const edge = await page.evaluate(async ({ cases, count, source, hostSource }) => {
        const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
        return (0, eval)("(" + source + ")")(bytes[0], bytes.slice(1), cases, hostSource);
    }, { cases: oracle.cases, count: files.length, source: runCases.toString(), hostSource: createRuntimeHashHost.toString() });
    assert.deepEqual(edge, node);
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, node: process.version, edge: browser.version(), results: node
    }, null, 2) + "\n");
    console.log("Node " + process.version + " and Edge " + browser.version() + " matched " + node.length +
        " Activator.CreateInstance(Type) results from the x86 CLR " + oracle.runtime +
        " (" + node.filter(result => result.value === "trapped").length + " value types and GetType()-only classes trap by name; MissingMethodException messages match).");
} finally { await browser.close(); }
