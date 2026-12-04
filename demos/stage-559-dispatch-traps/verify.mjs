import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";

// Stage 559 (decision 0196): a virtual call site whose dispatch expansion fails with a located -2.
// Strict compilation keeps the -2 at the call. CompileBundleTrapping builds anyway: the dispatcher
// keeps the receiver cases that bound (Bird), and an unsupported receiver (EventArgs) reaches the
// dispatcher's fallthrough, which records the site's trap in "\0trapMethod" and traps. Edge must
// match the x86 CLR for the bound receiver and stop at the named trap for the other.
const stageName = "stage-559-dispatch-traps";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });
const oraclePath = join(evidence, "oracle.json");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle/Oracle.csproj"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));
const hex = (value, digits) => value.toString(16).toUpperCase().padStart(digits, "0");
const expectedMessage = "StandardWasm cannot dispatch the virtual call to 'System.Object::ToString' (System.Private.CoreLib, MethodDef 0x" +
    hex(0x06000000 | oracle.site.toString, 8) + ") at IL_" + hex(oracle.site.offset, 4) + " of 'DispatchTraps.Probe::ReceiverToString' (" +
    oracle.assemblyName + ", MethodDef 0x" + hex(0x06000000 | oracle.site.row, 8) +
    // Stage 854: a site trap names the kind of receiver that failed; EventArgs is a host object with no Object arm.
    ") for some receiver types: host objects, which have no Object arm (StandardWasm status -2). The call fails when it reaches one.";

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
assert.equal(compiler.CompileBundleDetailed(bundle, entry(oracle.site.row), output, location), -2, "strict ReceiverToString");
assert.deepEqual(diagnostic(), [0, oracle.site.row, oracle.site.offset], "strict location");
const legsLength = compiler.CompileBundleDetailed(bundle, entry(oracle.legs.row), output, location);
assert.ok(legsLength > 0, "BirdLegs compiles strictly");
const legs = readModule(legsLength);

// Trapping: exactly the site trap, with its message.
const warnings = compiler.CreateTrapWarnings(16);
const messages = compiler.CreateBytes(1 << 14);
const length = compiler.CompileBundleTrapping(bundle, entry(oracle.site.row), output, location, warnings, messages);
assert.ok(length > 0 && length <= capacity, "trapping build of ReceiverToString returned " + length + " at " + diagnostic());
const module = readModule(length);
const count = compiler.ReadWarning(warnings, 0);
const size = compiler.ReadWarning(warnings, 6);
const message = String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, k)));
const record = [1, 2, 3, 4, 5].map(j => compiler.ReadWarning(warnings, j));
console.log("ReceiverToString: built " + length + " bytes with " + count + " trap(s)\n  trap 1: " + message);
assert.equal(count, 1, "one dispatch trap");
assert.deepEqual(record, [0, oracle.site.row, 0, oracle.site.row, oracle.site.offset], "the trap names the call site");
assert.equal(message, expectedMessage, "the dispatch trap's message");

async function runInPage(module, legs) {
    const site = (await WebAssembly.instantiate(new Uint8Array(module))).instance.exports;
    const results = { bird: site.run(0), birdTrap: site["\0trapMethod"].value };
    try {
        results.eventArgs = "returned " + site.run(1);
    } catch (error) {
        // A dispatch trap is a Wasm trap (RuntimeError), which managed handlers cannot catch.
        results.eventArgs = error instanceof WebAssembly.RuntimeError ? "trap" : "other: " + error;
    }
    results.eventArgsTrap = site["\0trapMethod"].value;
    results.legs = (await WebAssembly.instantiate(new Uint8Array(legs))).instance.exports.run();
    return results;
}

const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const edge = await page.evaluate(async ({ module, legs, source }) => (0, eval)("(" + source + ")")(module, legs),
        { module, legs, source: runInPage.toString() });
    assert.equal(edge.bird, oracle.bird, "ReceiverToString(0) dispatches to Bird.ToString like the CLR");
    assert.equal(edge.birdTrap, 0, "no trap fired for the bound receiver");
    assert.equal(edge.eventArgs, "trap", "ReceiverToString(1) stops at the dispatch trap (the CLR returns " + oracle.eventArgs + ")");
    assert.equal(edge.eventArgsTrap, 1, "\\0trapMethod names the dispatch trap");
    assert.equal(edge.legs, oracle.legs.expected, "BirdLegs matches the CLR");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ runtime: oracle.runtime, edge: browser.version(),
        strict: { status: -2, location: [0, oracle.site.row, oracle.site.offset] }, trap: { record, message }, results: edge,
        clr: { bird: oracle.bird, eventArgs: oracle.eventArgs, legs: oracle.legs.expected } }, null, 2) + "\n");
    console.log("Edge " + browser.version() + ": the bound receiver and BirdLegs matched the x86 CLR; the unsupported receiver stopped at trap 1.");
} finally { await browser.close(); }
