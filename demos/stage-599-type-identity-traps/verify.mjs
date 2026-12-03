import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";

// Stage 599 (decision 0180): GetType() table traps. TaiwanCalendar's constructor reaches CoreLib
// code whose GetType() table holds a compiler-made object-array layout with no runtime type
// identity. Strict compilation stops at -2 there. CompileBundleTrapping records that layout as a
// located trap (the table entry sets "\0trapMethod" and the table falls through to unreachable),
// so the entries build and return the x86 CLR's values in Edge.
const stageName = "stage-599-type-identity-traps";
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
const identityTrap = /^StandardWasm cannot give an object array \(compiler layout \d+\) a runtime type identity \(StandardWasm status -2\)\. GetType\(\) on such an object fails\.$/;

const warnings = compiler.CreateTrapWarnings(512);
const messages = compiler.CreateBytes(1 << 20);
const builds = [];
for (const item of oracle.entries) {
    // Strict mode: the GetType() table layout stays a build failure.
    const strict = compiler.CompileBundleDetailed(bundle, entry(item.row), output, location);
    assert.equal(strict, -2, item.name + " strict build stops at -2 (" + diagnostic() + ")");
    const length = compiler.CompileBundleTrapping(bundle, entry(item.row), output, location, warnings, messages);
    if (length < 1 || length > capacity) throw Error(item.name + ": trapping build returned " + length + " at " + diagnostic());
    const count = compiler.ReadWarning(warnings, 0);
    const traps = [];
    let at = 0;
    for (let i = 0; i < count; i++) {
        const field = j => compiler.ReadWarning(warnings, 1 + 6 * i + j);
        const size = field(5);
        traps.push({ assembly: field(0), methodDef: field(1), site: [field(2), field(3), field(4)],
            message: String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, at + k))) });
        at += size;
    }
    console.log(item.name + ": built " + length + " bytes with " + count + " trap(s)" +
        traps.map(trap => "\n  trap " + trap.assembly + "#" + trap.methodDef + " at " + trap.site.join(":") + ": " + trap.message).join(""));
    const table = traps.filter(trap => identityTrap.test(trap.message));
    assert.equal(table.length, 1, item.name + " records the GetType() table layout as one trap");
    // A table trap has no MethodDef: method row 0, site (owner, -layout, -1).
    assert.equal(table[0].methodDef, 0, item.name + " table trap has no method");
    assert.equal(table[0].site[2], -1, item.name + " table trap has no IL offset");
    builds.push({ name: item.name, strict, bytes: Array.from(readModule(length)), traps });
}

async function runInPage(builds) {
    const results = {};
    for (const build of builds) {
        const module = await WebAssembly.compile(new Uint8Array(build.bytes));
        if (WebAssembly.Module.imports(module).length) throw Error(build.name + " should import nothing");
        const exports = (await WebAssembly.instantiate(module)).exports;
        try { results[build.name] = exports.run(); }
        catch (error) { results[build.name] = error instanceof WebAssembly.Exception ? "managed exception" : "trap: " + error; }
        results[build.name + ".trap"] = exports["\0trapMethod"]?.value ?? null;
    }
    return results;
}

const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const edge = await page.evaluate(async ({ builds, source }) => (0, eval)("(" + source + ")")(builds),
        { builds: builds.map(({ name, bytes }) => ({ name, bytes })), source: runInPage.toString() });
    for (const item of oracle.entries) {
        assert.equal(edge[item.name], item.expected, item.name + " matches the x86 CLR");
        assert.equal(edge[item.name + ".trap"], 0, item.name + " fires no trap");
    }
    const results = { runtime: oracle.runtime, edge: browser.version(),
        entries: oracle.entries.map(item => ({ ...item, edge: edge[item.name] })),
        builds: builds.map(build => ({ entry: build.name, strict: build.strict, traps: build.traps })) };
    writeFileSync(join(evidence, "results.json"), JSON.stringify(results, null, 2) + "\n");
    console.log("Edge " + browser.version() + ": " + oracle.entries.map(item => item.name + " = " + edge[item.name]).join(", ") +
        " (x86 CLR " + oracle.entries.map(item => item.expected).join(", ") + ")");
} finally { await browser.close(); }
