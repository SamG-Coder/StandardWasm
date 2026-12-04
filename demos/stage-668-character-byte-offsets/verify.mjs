import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 668: String.Equals(..., OrdinalIgnoreCase) runs CoreLib's Ordinal.EqualsIgnoreCase_Scalar (MethodDef 14333),
// whose byte offset local (IntPtr.Zero, then += 4) addresses both strings' characters. Before this stage the
// compiler could not prove that offset even, a located -2 at IL 0x0E. Strict builds now stop at an unrelated site
// (`strictStop` below). The decision 0180
// trapping build turns that site into a trap, so Edge runs the ASCII comparisons for real: Probe.All must return
// the x86 CLR's value without reaching a trap.
const stageName = "stage-668-character-byte-offsets";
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
// Bundle index 4 is CoreLib (the last dependency).
// Where the strict build of String.Equals(..., OrdinalIgnoreCase) stops now: Unsafe.BitCast<TFrom, TTo> (MethodDef 33654,
// IL 0x35, `ldarga` of a generic argument, another lane's site). EqualsIgnoreCase_Scalar itself must compile (no trap).
const strictStop = [4, 33654, 53];
const started = Date.now();
const seconds = () => Math.round((Date.now() - started) / 1000) + " s";

for (const item of oracle.cases.filter(item => item.strict)) {
    const strict = compiler.CompileBundleDetailed(bundle, entry(item.row), output, location);
    assert.equal(strict, -2, item.name + " strict build");
    assert.deepEqual(diagnostic(), strictStop, item.name + " strict build stop");
    console.log(item.name + ": strict build stops at [" + strictStop + "], " + seconds());
}

// One trapping build of an entry; returns its module length and traps.
const warnings = compiler.CreateTrapWarnings(8192);
const messages = compiler.CreateBytes(1 << 23);
function trappingBuild(item) {
    const length = compiler.CompileBundleTrapping(bundle, entry(item.row), output, location, warnings, messages);
    if (length < 1 || length > capacity) throw Error(item.name + ": trapping build returned " + length + " at " + diagnostic());
    const count = compiler.ReadWarning(warnings, 0);
    assert.ok(count <= 8192, item.name + " recorded " + count + " traps; allocate at least that many warning records");
    const traps = [];
    let at = 0;
    for (let i = 0; i < count; i++) {
        const field = j => compiler.ReadWarning(warnings, 1 + 6 * i + j);
        const size = field(5);
        traps.push({ assembly: field(0), methodDef: field(1), site: [field(2), field(3), field(4)],
            message: String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, at + k))) });
        at += size;
    }
    // No trap may sit in Ordinal.EqualsIgnoreCase_Scalar: its offsets must compile.
    for (const trap of traps)
        assert.ok(!(trap.assembly === 4 && trap.methodDef === 14333),
            "trap in Ordinal.EqualsIgnoreCase_Scalar: " + JSON.stringify(trap));
    console.log(item.name + ": trapping build " + length + " bytes, " + traps.length + " trap(s), " + seconds());
    return { length, traps };
}

const all = oracle.all;
const { length, traps } = trappingBuild(all);
const count = traps.length;
// The trapping module holds most of CoreLib's reached code. It goes to the evidence directory and Edge
// fetches it, so the bytes never cross page.evaluate as a JS array (which exhausts Node's heap).
writeFileSync(join(evidence, "All.wasm"), readModule(length));
// Probe.Pairs reads two units at once; that read still reaches the located Unsafe.As trap (MethodDef 33647).
const pairs = oracle.pairs;
const pairsBuild = trappingBuild(pairs);
writeFileSync(join(evidence, "Pairs.wasm"), readModule(pairsBuild.length));
const unsafeAs = 33647;

// The module may import host services, so Edge instantiates it through the stage-74 launcher host.
async function runInPage(instantiateManagedModule, name) {
    const module = await WebAssembly.compile(await (await fetch("/module/" + name)).arrayBuffer());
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
    for (const name of ["All", "Pairs"])
        await page.route("**/module/" + name, route => route.fulfill({ contentType: "application/wasm",
            body: readFileSync(join(evidence, name + ".wasm")) }));
    await page.goto(server.url);
    const run = name => page.evaluate(async ({ source, name }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        return (0, eval)("(" + source + ")")(instantiateManagedModule, name);
    }, { source: runInPage.toString(), name });
    const edge = await run("All"), pairsEdge = await run("Pairs");
    const pairsFired = pairsEdge.trap ? pairsBuild.traps[pairsEdge.trap - 1] : null;
    const results = { runtime: oracle.runtime, edge: browser.version(), cases: oracle.cases,
        all: { ...all, edge: edge.value, trapOrdinal: edge.trap, fired: edge.trap ? traps[edge.trap - 1] : null, traps },
        pairs: { ...pairs, edge: pairsEdge.value, trapOrdinal: pairsEdge.trap, fired: pairsFired } };
    writeFileSync(join(evidence, "results.json"), JSON.stringify(results, null, 2) + "\n");
    assert.ok(!edge.trap, "All reached trap " + edge.trap + ": " + JSON.stringify(results.all.fired));
    assert.equal(edge.value, all.expected, "All in Edge");
    // The remaining gap, kept visible: the pair read reaches exactly the Unsafe.As trap, never a wrong value.
    assert.ok(pairsFired && pairsFired.assembly === 4 && pairsFired.methodDef === unsafeAs,
        "Pairs reaches the Unsafe.As trap: " + JSON.stringify(results.pairs));
    console.log("Edge " + browser.version() + " matched the x86 CLR " + oracle.runtime + " on Probe.All (" + all.expected +
        ", trapping build with " + count + " trap(s), none reached); Probe.Pairs reaches the located Unsafe.As trap; " +
        "the strict build stops at [" + strictStop + "]");
} finally {
    await browser.close();
    await server.close();
}
