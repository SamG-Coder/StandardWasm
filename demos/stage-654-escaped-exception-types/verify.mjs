import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 654 (decision 0180 diagnostics, #232): a trapping build exports "\0exceptionType" and a
// standardwasm.exceptionTypes custom section, so a host names the exact type of a managed exception that
// escapes the entry point. Edge must name the same type as the x86 CLR; a strict build gets neither.
const stageName = "stage-654-escaped-exception-types";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });
const oraclePath = join(evidence, "oracle.json");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle/Oracle.csproj"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));

const compilerBytes = readFileSync(process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm"));
const { instance: { exports: compiler } } = await WebAssembly.instantiate(compilerBytes);
const upload = bytes => {
    const array = compiler.CreateBytes(bytes.length);
    for (let i = 0; i < bytes.length; i++) compiler.SetByte(array, i, bytes[i]);
    return array;
};
const images = [oracle.assembly, ...oracle.dependencies].map(path => readFileSync(path));
const bundle = upload(Buffer.concat(images.flatMap(image => {
    const header = Buffer.alloc(4);
    header.writeUInt32LE(image.length);
    return [header, image];
})));
const entry = row => {
    const bytes = Buffer.alloc(11);
    bytes.writeUInt32LE(row, 0);
    bytes.writeUInt32LE(3, 4);
    bytes.write("run", 8, "ascii");
    return upload(bytes);
};
const capacity = 1 << 24;
const output = compiler.CreateBytes(capacity);
const location = compiler.CreateDiagnostic();
const readModule = length => Uint8Array.from({ length }, (_, i) => compiler.ReadByte(output, i));

const modules = {};
for (const item of oracle.cases) {
    const trapping = item.type !== null;
    const length = trapping
        ? compiler.CompileBundleTrapping(bundle, entry(item.row), output, location, compiler.CreateTrapWarnings(64), compiler.CreateBytes(1 << 16))
        : compiler.CompileBundleDetailed(bundle, entry(item.row), output, location);
    assert.ok(length > 0 && length <= capacity, item.name + " build returned " + length);
    modules[item.name] = readModule(length);
    const exported = WebAssembly.Module.exports(new WebAssembly.Module(modules[item.name])).some(e => e.name === "\0exceptionType");
    // Only a trapping build carries the diagnostic export, so strict modules stay byte-identical.
    assert.equal(exported, trapping, item.name + (trapping ? " lacks" : " has") + " the \\0exceptionType export");
}

async function runInPage(instantiateManagedModule, name) {
    const module = await WebAssembly.compile(await (await fetch("/module/" + name)).arrayBuffer());
    const exports = (await instantiateManagedModule(module, {}, [], {})).exports;
    try {
        return { value: exports.run() };
    } catch (error) {
        if (!(error instanceof WebAssembly.Exception) || !error.is(exports["\0object"])) return { error: String(error) };
        const index = exports["\0exceptionType"](error.getArg(exports["\0object"], 0));
        const bytes = new Uint8Array(WebAssembly.Module.customSections(module, "standardwasm.exceptionTypes")[0]);
        let at = 0;
        const leb = () => { let value = 0, shift = 0, byte; do { byte = bytes[at++]; value |= (byte & 0x7f) << shift; shift += 7; } while (byte & 0x80); return value; };
        const names = Array.from({ length: leb() }, () => { const length = leb(); at += length; return new TextDecoder().decode(bytes.subarray(at - length, at)); });
        return { type: names[index] ?? null };
    }
}

const server = await serveLaunch(0, new Uint8Array());
const browser = await chromium.launch({ channel: "msedge" }); // headless: no desktop window
try {
    const page = await browser.newPage();
    await page.route("**/module/*", route => route.fulfill({ contentType: "application/wasm",
        body: Buffer.from(modules[new URL(route.request().url()).pathname.split("/").pop()]) }));
    await page.goto(server.url);
    const outcomes = [];
    for (const item of oracle.cases) {
        const edge = await page.evaluate(async ({ source, name }) => {
            const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
            return (0, eval)("(" + source + ")")(instantiateManagedModule, name);
        }, { source: runInPage.toString(), name: item.name });
        outcomes.push({ name: item.name, clr: item.type ?? item.value, edge: edge.type ?? edge.value ?? edge.error });
        if (item.type !== null) assert.equal(edge.type, item.type, item.name + ": escaped exception type");
        else assert.equal(edge.value, item.value, item.name + ": value");
    }
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ runtime: oracle.runtime, edge: browser.version(), outcomes }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " named every escaped exception type as the x86 CLR " + oracle.runtime +
        " did: " + outcomes.map(o => o.name + " = " + o.edge).join(", "));
} finally {
    await browser.close();
    await server.close();
}
