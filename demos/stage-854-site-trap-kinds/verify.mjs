import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";

// Stage 854 (#232): a virtual call site whose dispatch fails for one kind of receiver names that kind in its trap message
// (SiteTrapKinds), so a WinForms trap list says which shape to fix. Each kernel's trapping build has one site trap with
// its kind; in Edge the bound receiver (0) returns the x86 CLR's value and the other one (1) stops at that trap.
const stage = join(root, "demos", "stage-854-site-trap-kinds");
const evidence = join(root, "artifacts", "stage-854-site-trap-kinds");
mkdirSync(evidence, { recursive: true });
const oraclePath = join(evidence, "oracle.json");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle/Oracle.csproj"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));
const kinds = {
    HostObject: "host objects, which have no Object arm",
    EnumBox: "boxed enums",
    ValueRoot: "boxed structs without their own override (ValueType's default body)",
};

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
const capacity = 1 << 23;
const output = compiler.CreateBytes(capacity);
const location = compiler.CreateDiagnostic();
const diagnostic = () => [0, 1, 2].map(i => compiler.ReadDiagnostic(location, i));

const builds = [];
for (const test of oracle.cases) {
    const warnings = compiler.CreateTrapWarnings(64);
    const messages = compiler.CreateBytes(1 << 16);
    const length = compiler.CompileBundleTrapping(bundle, entry(test.row), output, location, warnings, messages);
    assert.ok(length > 0 && length <= capacity, test.name + ": trapping build returned " + length + " at " + diagnostic());
    const count = compiler.ReadWarning(warnings, 0);
    const traps = [];
    let at = 0;
    for (let i = 0; i < count; i++) {
        const size = compiler.ReadWarning(warnings, 1 + 6 * i + 5);
        traps.push(String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, at + k))));
        at += size;
    }
    if (process.env.STANDARDWASM_PRINT_TRAPS) console.log(traps.join(String.fromCharCode(10)));
    const sites = traps.map((message, index) => ({ ordinal: index + 1, message })).filter(trap => trap.message.includes("cannot dispatch"));
    console.log(test.name + ": " + count + " trap(s); site traps:\n  " + sites.map(trap => "#" + trap.ordinal + " " + trap.message).join("\n  "));
    const named = sites.filter(trap => trap.message.includes("for some receiver types: " + kinds[test.name] + " (StandardWasm status -2)"));
    assert.equal(named.length, 1, test.name + ": one site trap names \"" + kinds[test.name] + "\"");
    builds.push({ name: test.name, module: Array.from({ length }, (_, i) => compiler.ReadByte(output, i)), trap: named[0].ordinal });
}

async function runInPage(builds) {
    const results = [];
    for (const build of builds) {
        const exports = (await WebAssembly.instantiate(new Uint8Array(build.module))).instance.exports;
        const bound = exports.run(0), boundTrap = exports["\0trapMethod"].value;
        let other;
        try { other = "returned " + exports.run(1); }
        catch (error) { other = error instanceof WebAssembly.RuntimeError ? "trap" : "other: " + error; }
        results.push({ name: build.name, bound, boundTrap, other, otherTrap: exports["\0trapMethod"].value });
    }
    return results;
}

const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const edge = await page.evaluate(async ({ builds, source }) => (0, eval)("(" + source + ")")(builds),
        { builds, source: runInPage.toString() });
    for (const result of edge) {
        const test = oracle.cases.find(candidate => candidate.name === result.name);
        const build = builds.find(candidate => candidate.name === result.name);
        assert.equal(result.bound, test.bound, result.name + "(0) matches the CLR");
        assert.equal(result.boundTrap, 0, result.name + "(0) fires no trap");
        assert.equal(result.other, "trap", result.name + "(1) stops at its site trap (the CLR returns " + test.other + ")");
        assert.equal(result.otherTrap, build.trap, result.name + "(1): \0trapMethod names the kind's site trap");
    }
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ runtime: oracle.runtime, edge: browser.version(), cases: oracle.cases, edge }, null, 2) + "\n");
    console.log("Edge " + browser.version() + ": " + edge.length + " kernels matched the x86 CLR for the bound receiver and stopped at their named site trap for the other.");
} finally { await browser.close(); }
