import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";

// Stage 796 (#232, lane A): a dispatch site trap (decision 0196) names the first receiver type whose case failed, so a
// trapping build's report says which class to fix. Animal.Clone's site has an Animal case and a Bird case; Bird's
// covariant-return override does not bind yet, so the trapping build keeps the Animal case and traps Bird. The message
// must name 'DispatchTrapReceivers.Bird'. Edge must match the x86 CLR for the Animal receiver and stop at trap 1 for Bird.
const stageName = "stage-796-dispatch-trap-receivers";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });
const oraclePath = join(evidence, "oracle.json");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle/Oracle.csproj"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));
const hex = (value, digits) => value.toString(16).toUpperCase().padStart(digits, "0");
const expectedMessage = "StandardWasm cannot dispatch the virtual call to 'DispatchTrapReceivers.Animal::Clone' (" + oracle.assemblyName +
    ", MethodDef 0x" + hex(0x06000000 | oracle.clone, 8) + ") at IL_" + hex(oracle.site.offset, 4) +
    " of 'DispatchTrapReceivers.Probe::CloneLegs' (" + oracle.assemblyName + ", MethodDef 0x" + hex(0x06000000 | oracle.site.row, 8) +
    ") for some receiver types, first 'DispatchTrapReceivers.Bird' (" + oracle.assemblyName + ", TypeDef 0x" +
    hex(0x02000000 | oracle.bird, 8) + ") (StandardWasm status -2). The call fails when it reaches one.";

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
const capacity = 1 << 22;
const output = compiler.CreateBytes(capacity);
const location = compiler.CreateDiagnostic();
const diagnostic = () => [0, 1, 2].map(i => compiler.ReadDiagnostic(location, i));
const readModule = length => Array.from({ length }, (_, i) => compiler.ReadByte(output, i));

// Strict: the located -2 at the call site.
assert.equal(compiler.CompileBundleDetailed(bundle, entry(oracle.site.row), output, location), -2, "strict CloneLegs");
assert.deepEqual(diagnostic(), [0, oracle.site.row, oracle.site.offset], "strict location");

// Trapping: exactly the site trap, naming Bird.
const warnings = compiler.CreateTrapWarnings(16);
const messages = compiler.CreateBytes(1 << 14);
const length = compiler.CompileBundleTrapping(bundle, entry(oracle.site.row), output, location, warnings, messages);
assert.ok(length > 0 && length <= capacity, "trapping build of CloneLegs returned " + length + " at " + diagnostic());
const module = readModule(length);
const count = compiler.ReadWarning(warnings, 0);
const size = compiler.ReadWarning(warnings, 6);
const message = String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, k)));
console.log("CloneLegs: built " + length + " bytes with " + count + " trap(s)\n  trap 1: " + message);
assert.equal(count, 1, "one dispatch trap");
assert.equal(message, expectedMessage, "the dispatch trap names the failing receiver");

async function runInPage(module) {
    const site = (await WebAssembly.instantiate(new Uint8Array(module))).instance.exports;
    const results = { animal: site.run(0), animalTrap: site["\0trapMethod"].value };
    try { results.bird = "returned " + site.run(1); }
    catch (error) { results.bird = error instanceof WebAssembly.RuntimeError ? "trap" : "other: " + error; }
    results.birdTrap = site["\0trapMethod"].value;
    return results;
}

const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const edge = await page.evaluate(async ({ module, source }) => (0, eval)("(" + source + ")")(module),
        { module, source: runInPage.toString() });
    assert.equal(edge.animal, oracle.animal, "CloneLegs(0) dispatches to Animal.Clone like the CLR");
    assert.equal(edge.animalTrap, 0, "no trap fired for the bound receiver");
    assert.equal(edge.bird, "trap", "CloneLegs(1) stops at the dispatch trap (the CLR returns " + oracle.birdLegs + ")");
    assert.equal(edge.birdTrap, 1, "\\0trapMethod names the dispatch trap");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ runtime: oracle.runtime, edge: browser.version(), message,
        results: edge, clr: { animal: oracle.animal, bird: oracle.birdLegs } }, null, 2) + "\n");
    console.log("Edge " + browser.version() + ": the Animal receiver matched the x86 CLR; Bird stopped at trap 1, whose message names it.");
} finally { await browser.close(); }
