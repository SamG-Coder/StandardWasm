import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import * as host from "../../scripts/native-imports.mjs";

// Stage 570 (#329 swarm G3, decision 0186): pinned `ref int`, `ref long` and `ref nint` parameters
// passed to P/Invokes, the shape of CoreLib's LibraryImport stubs (Interop.Globalization.GetLocaleInfoInt,
// Kernel32.GetProcessTimes, Ole32.CoGetContextToken). The x86 CLR runs the fixture against the real
// kernel32 Interlocked exports. Node and Edge run the same DLL with host entries that implement those
// exports over memory 0 and must return the CLR's values; Reject* kernels must be diagnosed (-2).
const stage = join(root, "demos", "stage-570-pinned-scalar-parameters");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "pinned-scalar-parameters");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "PinnedScalarParameters.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const files = [compilerPath, ...oracle.files].map(path => readFileSync(path));

async function runCases(compiler, images, cases, host) {
    // The x86 kernel32 Interlocked exports, over memory 0: each returns the old value of its
    // aligned target and writes the new one (InterlockedExchangeAdd wraps at 32 bits).
    const view = state => new DataView(state.memory.buffer);
    const registry = {
        ...host.windowsScalars,
        "kernel32!InterlockedExchangeAdd": (state, target, value) => {
            const old = view(state).getInt32(target, true);
            view(state).setInt32(target, (old + value) | 0, true);
            return old;
        },
        "kernel32!InterlockedExchange": (state, target, value) => {
            const old = view(state).getInt32(target, true);
            view(state).setInt32(target, value, true);
            return old;
        },
        "kernel32!InterlockedCompareExchange64": (state, target, exchange, comparand) => {
            const old = view(state).getBigInt64(target, true);
            if (old === comparand) view(state).setBigInt64(target, exchange, true);
            return old;
        },
        // The current process (pseudo handle -1): a fixed creation FILETIME, a zero exit time and
        // distinct kernel and user times, each written to its own pointer.
        "kernel32!GetProcessTimes": (state, process, creation, exit, kernel, user) => {
            if (process !== -1) return 0;
            view(state).setBigInt64(creation, 134000000000000000n, true);
            view(state).setBigInt64(exit, 0n, true);
            view(state).setBigInt64(kernel, 156250n, true);
            view(state).setBigInt64(user, 312500n, true);
            return 1;
        },
        // Windows' default working-set bounds for a new process (SIZE_T is 32-bit on wasm32 and x86).
        "kernel32!GetProcessWorkingSetSize": (state, process, minimum, maximum) => {
            if (process !== -1) return 0;
            view(state).setInt32(minimum, 204800, true);
            view(state).setInt32(maximum, 1413120, true);
            return 1;
        },
    };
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
        const status = build.CompileBundleDetailed(bundle, upload(bytes), output, location);
        const diagnostic = [0, 1, 2].map(i => build.ReadDiagnostic(location, i));
        if (test.rejected) {
            if (status !== -2) throw Error(test.name + " must be diagnosed (-2) but returned " + status);
            results.push({ name: test.name, value: "diagnosed" });
            continue;
        }
        if (status < 1 || status > capacity) throw Error(test.name + " returned " + status + " at " + diagnostic);
        const code = Uint8Array.from({ length: status }, (_, i) => build.ReadByte(output, i));
        const module = await WebAssembly.compile(code);
        const memory = new WebAssembly.Memory({ initial: 1 });
        const state = { system: 0, pinvoke: 0, memory };
        const imports = host.nativeImports(module, registry, state);
        for (const entry of WebAssembly.Module.imports(module))
            if (entry.kind === "memory") (imports[entry.module] ??= {})[entry.name] = memory;
        const instance = await WebAssembly.instantiate(module, imports);
        let value;
        try { value = String(instance.exports.run()); }
        catch (error) { throw Error(test.name + " trapped: " + error.message); }
        if (value !== test.expected) throw Error(test.name + " returned " + value + ", the CLR " + test.expected);
        results.push({ name: test.name, value });
    }
    return results;
}

const node = await runCases(files[0], files.slice(1), oracle.cases, host);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const registry = readFileSync(join(root, "scripts", "native-imports.mjs"));
    await page.route("http://127.0.0.1/**", route => {
        const path = new URL(route.request().url()).pathname;
        if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
        if (path === "/native-imports.mjs") return route.fulfill({ contentType: "text/javascript", body: registry });
        return route.fulfill({ contentType: "application/octet-stream", body: files[Number(path.slice(1))] });
    });
    await page.goto("http://127.0.0.1/");
    const edge = await page.evaluate(async ({ cases, count, source }) => {
        const host = await import("/native-imports.mjs");
        const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
        return (0, eval)("(" + source + ")")(bytes[0], bytes.slice(1), cases, host);
    }, { cases: oracle.cases, count: files.length, source: runCases.toString() });
    assert.deepEqual(edge, node);
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, node: process.version, edge: browser.version(), results: node
    }, null, 2) + "\n");
    console.log("Node " + process.version + " and Edge " + browser.version() + " matched " + node.length +
        " pinned scalar parameter results from the x86 CLR " + oracle.runtime +
        " (int, uint, long and nint locals, array elements and fields through LibraryImport stubs; an escaping pointer diagnosed).");
} finally { await browser.close(); }
