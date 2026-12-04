import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { createRuntimeHashHost } from "../../scripts/runtime-hash-host.mjs";

// Stage 540 (#329 lane A): String.GetHashCode. CoreLib hashes Unsafe.As<char, byte>(ref _firstChar) with Marvin; the
// compiler gives Marvin's own IL a read-only byte view over a little-endian copy of the characters. The host answers
// BCryptGenRandom with fixed bytes, and the oracle computes CoreLib's Marvin.ComputeHash32 with that seed, so Node and
// Edge must return exactly those hashes; the comparison kernels must match the x86 CLR.
const stage = join(root, "demos", "stage-540-string-hash-codes");
const compiler = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compiler)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "string-hash-codes");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "StringHashCodes.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const files = [compiler, ...oracle.files].map(path => readFileSync(path));

async function runCases(compiler, images, cases, seed, hostSource) {
    const createRuntimeHashHost = (0, eval)("(" + hostSource + ")");
    // Decisions 0162/0163: String.GetHashCode is Marvin with the host's `standardwasm:runtime` seed. CoreCLR builds
    // Marvin.DefaultSeed from the first eight random bytes as a little-endian ulong, so the host returns exactly the
    // seed the oracle hashed with (the same bytes this runner gives BCryptGenRandom).
    let marvinSeed = 0n;
    for (let i = 7; i >= 0; i--) marvinSeed = marvinSeed << 8n | BigInt(seed[i % seed.length] & 0xff);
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
        if (test.rejected) {
            if (status !== -2) throw Error(test.name + " must be diagnosed (-2) but returned " + status);
            results.push({ name: test.name, value: "diagnosed" });
            continue;
        }
        if (status < 1 || status > capacity)
            throw Error(test.name + " returned " + status + " at " + [0, 1, 2].map(i => build.ReadDiagnostic(location, i)));
        const code = Uint8Array.from({ length: status }, (_, i) => build.ReadByte(output, i));
        const module = await WebAssembly.compile(code);
        // Linear memory, and BCryptGenRandom answered with the oracle's seed bytes so Marvin's
        // per-process seed is the one the oracle hashed with.
        const memory = new WebAssembly.Memory({ initial: 1 });
        const imports = {};
        const runtime = createRuntimeHashHost({ stringSeed: marvinSeed });
        for (const entry of WebAssembly.Module.imports(module)) {
            if (entry.kind === "memory") (imports[entry.module] ??= {})[entry.name] = memory;
            else if (entry.module === "standardwasm:win32" && entry.name === "bCryptGenRandom")
                (imports[entry.module] ??= {})[entry.name] = (algorithm, buffer, length) => {
                    const view = new Uint8Array(memory.buffer);
                    for (let i = 0; i < length; i++) view[buffer + i] = seed[i % seed.length];
                    return 0;
                };
            else if (entry.module === "standardwasm:runtime" && (entry.name === "stringHashSeed" || entry.name === "identityHash"))
                (imports[entry.module] ??= {})[entry.name] = runtime[entry.name];
            else throw Error(test.name + " imports " + entry.module + "!" + entry.name);
        }
        const instance = await WebAssembly.instantiate(module, imports);
        let value;
        try { value = String(instance.exports.run()); }
        catch (error) { throw Error(test.name + " trapped: " + error.message); }
        if (value !== test.expected) throw Error(test.name + " returned " + value + ", the CLR " + test.expected);
        results.push({ name: test.name, value });
    }
    return results;
}

const node = await runCases(files[0], files.slice(1), oracle.cases, oracle.seed, createRuntimeHashHost.toString());
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    await page.route("http://127.0.0.1/**", route => {
        const path = new URL(route.request().url()).pathname;
        if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
        return route.fulfill({ contentType: "application/octet-stream", body: files[Number(path.slice(1))] });
    });
    await page.goto("http://127.0.0.1/");
    const edge = await page.evaluate(async ({ cases, count, source, seed, hostSource }) => {
        const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
        return (0, eval)("(" + source + ")")(bytes[0], bytes.slice(1), cases, seed, hostSource);
    }, { cases: oracle.cases, count: files.length, source: runCases.toString(), seed: oracle.seed, hostSource: createRuntimeHashHost.toString() });
    assert.deepEqual(edge, node);
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, node: process.version, edge: browser.version(), results: node
    }, null, 2) + "\n");
    console.log("Node " + process.version + " and Edge " + browser.version() + " matched " + node.length +
        " string hash results from the x86 CLR " + oracle.runtime +
        " (Marvin over a byte view of the characters, seeded by the host).");
} finally { await browser.close(); }
