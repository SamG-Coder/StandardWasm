import assert from "node:assert/strict";
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { verifyManagedDemo } from "../../scripts/managed-demo-parity.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 882 (decision 0110 amendment; #232 rows 459, 862 and 1024): Dictionary<Type, ...> makes ObjectEqualityComparer<Type>,
// whose GetHashCode copies its Type argument into a T local (ldarga; initobj/ldobj !0) and whose Equals calls
// `constrained. !0 callvirt Object::Equals` on the argument's address. A virtual slot declared over a generic parameter now
// keeps the descriptor-capable Type class instead of the descriptor ABI, so the parameter, T locals and !0 cells share one
// representation; descriptors flow through them as plain moves, and Object's root slots dispatch through the descriptor arm.
//
// The strict parity harness runs every case in Edge. ComparerHash and TypeLocal match the x86 CLR; ComparerEquals,
// GenericLocal and DictionaryLookup compile past the comparer bodies and stop at recorded sites (Type.op_Equality's virtual
// Type.Equals for non-RuntimeType operands, CoreLib 2891 IL 0x20, and the NLS resource compare, 13365 IL 0x01). Probe.All
// then runs those three in one decision 0180 trapping build in Edge, which must match the CLR without reaching a trap.
const stageName = "stage-882-type-descriptor-locals";
await verifyManagedDemo(stageName);
const evidence = join(root, "artifacts", stageName);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));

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
const diagnostic = () => [0, 1, 2].map(i => compiler.ReadDiagnostic(location, i));
const readModule = length => Uint8Array.from({ length }, (_, i) => compiler.ReadByte(output, i));
const started = Date.now();
const seconds = () => Math.round((Date.now() - started) / 1000) + " s";

const all = oracle.all;
const warnings = compiler.CreateTrapWarnings(8192);
const messages = compiler.CreateBytes(1 << 23);
const length = compiler.CompileBundleTrapping(bundle, entry(all.row), output, location, warnings, messages);
if (length < 1 || length > capacity) throw Error("All: trapping build returned " + length + " at " + diagnostic());
const count = compiler.ReadWarning(warnings, 0);
assert.ok(count <= 8192, "All recorded " + count + " traps; allocate at least that many warning records");
const traps = [];
let at = 0;
for (let i = 0; i < count; i++) {
    const field = j => compiler.ReadWarning(warnings, 1 + 6 * i + j);
    const size = field(5);
    traps.push({ assembly: field(0), methodDef: field(1), site: [field(2), field(3), field(4)],
        message: String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, at + k))) });
    at += size;
}
// The trapping module holds most of CoreLib's reached code. Edge fetches it from the evidence directory.
writeFileSync(join(evidence, "All.wasm"), readModule(length));
console.log("All: trapping build " + length + " bytes, " + count + " trap(s), " + seconds());

// The module may import host services, so Edge instantiates it through the stage-74 launcher host.
async function runInPage(instantiateManagedModule) {
    const module = await WebAssembly.compile(await (await fetch("/module/All")).arrayBuffer());
    const exports = (await instantiateManagedModule(module, {}, [], {})).exports;
    let value;
    try { value = exports.run(); }
    catch (error) { value = error instanceof WebAssembly.Exception ? "managed exception" : "trap: " + error; }
    return { value, trap: exports["\0trapMethod"]?.value ?? null };
}

const server = await serveLaunch(0, new Uint8Array());
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    await page.route("**/module/All", route => route.fulfill({ contentType: "application/wasm",
        body: readFileSync(join(evidence, "All.wasm")) }));
    await page.goto(server.url);
    const edge = await page.evaluate(async source => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        return (0, eval)("(" + source + ")")(instantiateManagedModule);
    }, runInPage.toString());
    const results = { runtime: oracle.runtime, edge: browser.version(), cases: oracle.cases,
        all: { ...all, edge: edge.value, trapOrdinal: edge.trap, fired: edge.trap ? traps[edge.trap - 1] : null, traps } };
    writeFileSync(join(evidence, "trapping-results.json"), JSON.stringify(results, null, 2) + "\n");
    assert.ok(!edge.trap, "All reached trap " + edge.trap + ": " + JSON.stringify(results.all.fired));
    assert.equal(edge.value, all.expected, "All in Edge");
    console.log("Edge " + browser.version() + " matched the x86 CLR " + oracle.runtime + " on the three" +
        " comparer and dictionary cases (one trapping build of Probe.All with " + count + " trap(s), none reached)");
} finally {
    await browser.close();
    await server.close();
}
