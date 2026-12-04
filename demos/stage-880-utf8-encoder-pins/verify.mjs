import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 880 (#232 startup rows 558 and 566): UTF8Encoding's char[], string and span overloads pin their arguments
// (`fixed`) around GetByteCountCommon/GetBytesCommon. GetBytes(string, int, int, byte[], int) passes `pChars + charIndex`
// to GetBytesCommon, which ReadOnlyStringPins now proves read-only (NativeInputPins accepts a value-only offset added to
// the pin's pointer), so the string becomes decision 0077's frame copy instead of a trap at CoreLib MethodDef 19428 IL 96.
// GetBytes(ReadOnlySpan<char>, Span<byte>) over a stackalloc buffer pins a native byte view: it now pins to the view's own
// address (PinnedArraysWasm.Pin) instead of copying through a null owner array, which raised a null dereference.
//
// Strict compilation of any case stops in the argument-exception path's resource lookup at
// CompareInfo.NlsCompareStringOrdinalIgnoreCase [CoreLib, 13365, IL 0x01], so, as in Stage 641, one decision 0180 trapping
// build of Probe.All (every case folded) runs in Edge. It must return the x86 CLR's value without reaching a trap, and no
// trap may sit in UTF8Encoding's GetByteCount/GetBytes overloads or their Common helpers (MethodDefs 19422-19433).
const stageName = "stage-880-utf8-encoder-pins";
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
const diagnostic = () => [0, 1, 2].map(i => compiler.ReadDiagnostic(location, i));
const readModule = length => Uint8Array.from({ length }, (_, i) => compiler.ReadByte(output, i));
// Bundle index 3 is CoreLib (the last dependency).
const coreLib = 3;
const resourceStop = [coreLib, 13365, 1];
const started = Date.now();
const seconds = () => Math.round((Date.now() - started) / 1000) + " s";

for (const item of oracle.cases.filter(item => item.strict)) {
    const strict = compiler.CompileBundleDetailed(bundle, entry(item.row), output, location);
    assert.equal(strict, -2, item.name + " strict build");
    // Before the fix this was [3, 19428, 96]: the string pin in UTF8Encoding.GetBytes(string, int, int, byte[], int).
    assert.deepEqual(diagnostic(), resourceStop, item.name + " strict build stops past UTF8Encoding's pins");
    console.log(item.name + ": strict build stops at [" + resourceStop + "], " + seconds());
}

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
for (const trap of traps)
    assert.ok(!(trap.assembly === coreLib && trap.methodDef >= 19422 && trap.methodDef <= 19433),
        "trap in UTF8Encoding's pinned overloads: " + JSON.stringify(trap));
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
    writeFileSync(join(evidence, "results.json"), JSON.stringify(results, null, 2) + "\n");
    assert.ok(!edge.trap, "All reached trap " + edge.trap + ": " + JSON.stringify(results.all.fired));
    assert.equal(edge.value, all.expected, "All in Edge");
    console.log("Edge " + browser.version() + " matched the x86 CLR " + oracle.runtime + " on all " + oracle.cases.length +
        " UTF8Encoding cases (one trapping build with " + count + " trap(s), none reached; strict builds stop at [" +
        resourceStop + "])");
} finally {
    await browser.close();
    await server.close();
}
