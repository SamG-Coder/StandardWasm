import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { createRuntimeHashHost } from "../../scripts/runtime-hash-host.mjs";

// Stage 680 (#453, decisions 0162 and 0163): Object identity hash codes from the host's table and the
// root Object slots (Equals, GetHashCode, ToString) dispatched on Object-typed receivers. The x86
// CLR runs the same DLL as the oracle; Edge must return its values. Hash values are unspecified, so
// the kernels report properties of them; string hashes use a fixed Marvin seed so they can be compared
// exactly with CoreLib's Marvin. A module imports `standardwasm:runtime` / `identityHash` and
// `stringHashSeed` as it needs them; this runner supplies them per instance.
const stage = join(root, "demos", "stage-680-root-object-slots");
const compiler = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compiler)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "root-object-slots");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "RootObjectSlots.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const files = [compiler, ...oracle.files].map(path => readFileSync(path));

async function runCases(compiler, images, cases, hostSource, stringSeed) {
    const createRuntimeHashHost = (0, eval)("(" + hostSource + ")");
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
        const hashes = createRuntimeHashHost({ stringSeed: BigInt(stringSeed) });
        const runtime = {};
        const imports = {};
        for (const { module: owner, name, kind } of WebAssembly.Module.imports(module)) {
            // Decision 0060: some CoreLib paths in the closure use the host-lent linear memory 0.
            if (owner === "standardwasm:resources" && name === "memory" && kind === "memory") {
                imports[owner] = { memory: new WebAssembly.Memory({ initial: 1 }) };
                continue;
            }
            if (owner !== "standardwasm:runtime" || (name !== "identityHash" && name !== "stringHashSeed"))
                throw Error(test.name + " requests an unexpected import " + owner + "/" + name);
            runtime[name] = hashes[name];
        }
        if (Object.keys(runtime).length) imports["standardwasm:runtime"] = runtime;
        const instance = await WebAssembly.instantiate(module, imports);
        const value = String(instance.exports.run());
        if (value !== test.expected) throw Error(test.name + " returned " + value + ", the CLR " + test.expected);
        results.push({ name: test.name, value });
    }
    return results;
}

const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    await page.route("http://127.0.0.1/**", route => {
        const path = new URL(route.request().url()).pathname;
        if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
        return route.fulfill({ contentType: "application/octet-stream", body: files[Number(path.slice(1))] });
    });
    await page.goto("http://127.0.0.1/");
    const edge = await page.evaluate(async ({ cases, count, source, hostSource, stringSeed }) => {
        const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
        return (0, eval)("(" + source + ")")(bytes[0], bytes.slice(1), cases, hostSource, stringSeed);
    }, { cases: oracle.cases, count: files.length, source: runCases.toString(), hostSource: createRuntimeHashHost.toString(),
        stringSeed: oracle.stringSeed });
    assert.equal(edge.length, oracle.cases.length);
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, edge: browser.version(), results: edge
    }, null, 2) + "\n");
    const diagnosed = oracle.cases.filter(test => test.rejected).length;
    console.log("Edge " + browser.version() + " matched " + (edge.length - diagnosed) +
        " root Object slot and identity hash results from the x86 CLR " + oracle.runtime +
        " (identity hashes; Equals, GetHashCode and ToString on Object receivers: plain, overriding, string, boxed int" +
        " and array; String.GetHashCode as CoreLib's Marvin with a fixed seed)" + (diagnosed ? "; " + diagnosed + " diagnosed." : "."));
} finally { await browser.close(); }
