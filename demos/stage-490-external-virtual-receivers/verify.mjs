import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Stage 490 (#426, decision 0143): class virtual dispatch on receivers that cross the export
// boundary. One module exports every fixture method; Edge calls Make/Hold/Line, hands the
// returned managed references back to the consuming exports and must match the x86 CLR running
// the same call sequences. An interface-typed export parameter must stay diagnosed (-2).
const stage = join(root, "demos", "stage-490-external-virtual-receivers");
const compiler = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compiler)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "external-virtual-receivers");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "netstandard2.0", "ExternalReceiverFixture.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const files = [compiler, ...oracle.files].map(path => readFileSync(path));

async function runCases(compiler, images, oracle) {
    const { instance: { exports: build } } = await WebAssembly.instantiate(compiler);
    const capacity = 1 << 22;
    const output = build.CreateBytes(capacity);
    const location = build.CreateDiagnostic();
    function upload(bytes) {
        const array = build.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) build.SetByte(array, i, bytes[i]);
        return array;
    }
    function pack(parts) {
        const packed = new Uint8Array(parts.reduce((size, part) => size + 4 + part.length, 0));
        let offset = 0;
        for (const part of parts) {
            new DataView(packed.buffer).setUint32(offset, part.length, true);
            packed.set(part, offset + 4);
            offset += 4 + part.length;
        }
        return packed;
    }
    // A manifest entry is the MethodDef row, the name length and the ASCII export name.
    function manifest(entries) {
        const bytes = new Uint8Array(entries.reduce((size, { name }) => size + 8 + name.length, 0));
        const view = new DataView(bytes.buffer);
        let at = 0;
        for (const { name, row } of entries) {
            view.setUint32(at, row, true);
            view.setUint32(at + 4, name.length, true);
            for (let i = 0; i < name.length; i++) bytes[at + 8 + i] = name.charCodeAt(i);
            at += 8 + name.length;
        }
        return bytes;
    }
    const bundle = upload(pack(images.map(image => new Uint8Array(image))));
    const where = () => [0, 1, 2].map(i => build.ReadDiagnostic(location, i));

    const results = [];
    for (const entry of oracle.rejected) {
        const status = build.CompileBundleDetailed(bundle, upload(manifest([entry])), output, location);
        if (status !== -2) throw Error(entry.name + " must be diagnosed (-2) but returned " + status);
        results.push({ name: "Rejected." + entry.name, value: "diagnosed at " + where() });
    }
    const status = build.CompileBundleDetailed(bundle, upload(manifest(oracle.exports)), output, location);
    if (status < 1 || status > capacity) throw Error("The fixture exports returned " + status + " at " + where());
    const code = Uint8Array.from({ length: status }, (_, i) => build.ReadByte(output, i));
    const { exports } = await WebAssembly.instantiate(await WebAssembly.compile(code));
    for (const test of oracle.cases) {
        const values = [];
        for (const step of test.steps)
            values.push(exports[step.export](...step.arguments.map(a => typeof a === "string" ? values[Number(a.slice(1))] : a)));
        const value = String(values[values.length - 1]);
        if (value !== test.expected) throw Error(test.name + " returned " + value + ", the CLR " + test.expected);
        results.push({ name: test.name, value });
    }
    return { size: status, results };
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
    const edge = await page.evaluate(async ({ oracle, count, source }) => {
        const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
        return (0, eval)("(" + source + ")")(bytes[0], bytes.slice(1), oracle);
    }, { oracle, count: files.length, source: runCases.toString() });
    assert.equal(edge.results.length, oracle.cases.length + oracle.rejected.length);
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, edge: browser.version(), moduleBytes: edge.size, results: edge.results
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " matched " + oracle.cases.length +
        " external-receiver virtual dispatch results from the x86 CLR " + oracle.runtime +
        " (abstract, virtual, interface through base, override chain, sealed, fields, arrays, null receivers) in a " +
        edge.size + "-byte module; " + oracle.rejected.length + " interface export parameter diagnosed.");
} finally { await browser.close(); }
