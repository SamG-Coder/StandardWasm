import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import * as host from "../../scripts/native-imports.mjs";

// Stage 436 (#329 lane A, decision 0145): a pinned `ref char` parameter passed to a P/Invoke, the
// shape of CoreLib's Interop.Kernel32.GetEnvironmentVariable. Environment.GetEnvironmentVariable
// offers a stackalloc buffer (native memory) and grows into an ArrayPool char[] (a managed owner).
// The x86 CLR runs the fixture against the real kernel32 with the oracle's environment. Node and
// Edge run the same DLL with a GetEnvironmentVariableW host entry over that environment and must
// return the CLR's values; Reject* kernels must be diagnosed (status -2).
const stage = join(root, "demos", "stage-436-pinned-character-parameters");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "pinned-character-parameters");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "PinnedCharacterParameters.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const files = [compilerPath, ...oracle.files].map(path => readFileSync(path));

async function runCases(compiler, images, cases, host, environment) {
    // kernel32!GetEnvironmentVariableW over `environment`: the value and a NUL when it fits (the
    // result is its length), otherwise the required size including the NUL. Windows (observed on
    // the x86 CLR oracle) then writes a NUL at buffer[0] and leaves the rest of the buffer alone.
    // A missing variable returns 0 with ERROR_ENVVAR_NOT_FOUND (203).
    function getEnvironmentVariable(state, name, buffer, size) {
        const view = new DataView(state.memory.buffer);
        let key = "";
        for (let at = name; view.getUint16(at, true) !== 0; at += 2) key += String.fromCharCode(view.getUint16(at, true));
        if (!Object.hasOwn(environment, key)) { state.system = 203; return 0; }
        const value = environment[key];
        if (value.length + 1 > size) {
            if (size > 0) view.setUint16(buffer, 0, true);
            return value.length + 1;
        }
        for (let i = 0; i < value.length; i++) view.setUint16(buffer + 2 * i, value.charCodeAt(i), true);
        view.setUint16(buffer + 2 * value.length, 0, true);
        return value.length;
    }
    const registry = { ...host.windowsScalars, "kernel32!GetEnvironmentVariableW": getEnvironmentVariable };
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

const node = await runCases(files[0], files.slice(1), oracle.cases, host, oracle.environment);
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
    const edge = await page.evaluate(async ({ cases, count, source, environment }) => {
        const host = await import("/native-imports.mjs");
        const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
        return (0, eval)("(" + source + ")")(bytes[0], bytes.slice(1), cases, host, environment);
    }, { cases: oracle.cases, count: files.length, source: runCases.toString(), environment: oracle.environment });
    assert.deepEqual(edge, node);
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, node: process.version, edge: browser.version(), results: node
    }, null, 2) + "\n");
    console.log("Node " + process.version + " and Edge " + browser.version() + " matched " + node.length +
        " pinned character parameter results from the x86 CLR " + oracle.runtime +
        " (stackalloc and char[] buffers through a pinned ref char P/Invoke; an escaping pointer diagnosed).");
} finally { await browser.close(); }
