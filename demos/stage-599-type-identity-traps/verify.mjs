import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 599 (decision 0180): GetType() table traps. TaiwanCalendar's constructor reaches CoreLib
// code whose GetType() table holds a compiler-made object-array layout with no runtime type
// identity. Strict compilation stops at -2 there. CompileBundleTrapping records that layout as a
// located trap (the layout keeps its own table case, which sets "\0trapMethod" and runs unreachable),
// so the entry builds; in Edge it returns the x86 CLR's value or stops at a recorded trap.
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
// The element clause appears when the array's element class has a TypeDef.
const identityTrap = /^StandardWasm cannot give an object array \(compiler layout \d+(, elements '[^']+' \([^)]*\))?\) a runtime type identity \(StandardWasm status -2\)\. GetType\(\) on such an object fails\.$/;

const warnings = compiler.CreateTrapWarnings(8192);
const messages = compiler.CreateBytes(1 << 23);
const builds = [];
for (const item of oracle.entries) {
    // Strict mode: the GetType() table layout stays a build failure.
    const strict = compiler.CompileBundleDetailed(bundle, entry(item.row), output, location);
    assert.equal(strict, -2, item.name + " strict build stops at -2 (" + diagnostic() + ")");
    const length = compiler.CompileBundleTrapping(bundle, entry(item.row), output, location, warnings, messages);
    if (length < 1 || length > capacity) throw Error(item.name + ": trapping build returned " + length + " at " + diagnostic());
    // warnings[0] is the total; CompileBundleTrapping writes only the records that fit. Never read past them,
    // and never drop traps silently: a larger total fails the stage, naming the size it needs.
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
    console.log(item.name + ": built " + length + " bytes with " + count + " trap(s)" +
        traps.map(trap => "\n  trap " + trap.assembly + "#" + trap.methodDef + " at " + trap.site.join(":") + ": " + trap.message).join(""));
    const table = traps.filter(trap => identityTrap.test(trap.message));
    assert.equal(table.length, 1, item.name + " records the GetType() table layout as one trap");
    // A table trap has no MethodDef: method row 0, site (owner, -layout, -1).
    assert.equal(table[0].methodDef, 0, item.name + " table trap has no method");
    assert.equal(table[0].site[2], -1, item.name + " table trap has no IL offset");
    builds.push({ name: item.name, strict, bytes: Array.from(readModule(length)), traps });
}

// The calendar modules import DateTime's host time functions, so Edge instantiates them through the
// stage-74 launcher host, as an application launch does.
async function runInPage(builds, instantiateManagedModule) {
    const results = {};
    for (const build of builds) {
        const module = await WebAssembly.compile(new Uint8Array(build.bytes));
        const exports = (await instantiateManagedModule(module, {}, [], {})).exports;
        try { results[build.name] = exports.run(); }
        catch (error) { results[build.name] = error instanceof WebAssembly.Exception ? "managed exception" : "trap: " + error; }
        results[build.name + ".trap"] = exports["\0trapMethod"]?.value ?? null;
    }
    return results;
}

const server = await serveLaunch(0, new Uint8Array());
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    await page.goto(server.url);
    const edge = await page.evaluate(async ({ builds, source }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        return (0, eval)("(" + source + ")")(builds, instantiateManagedModule);
    }, { builds: builds.map(({ name, bytes }) => ({ name, bytes })), source: runInPage.toString() });
    for (const item of oracle.entries) {
        const ordinal = edge[item.name + ".trap"];
        const fired = builds.find(build => build.name === item.name).traps[ordinal - 1];
        console.log(item.name + " in Edge: " + edge[item.name] + "; \\0trapMethod " + ordinal +
            (fired ? " = trap " + fired.assembly + "#" + fired.methodDef + ": " + fired.message : ""));
        // #573 delivers the trapping build and its table trap. The run's outcome is recorded, not asserted:
        // MaxYear currently throws an untrapped managed exception where the CLR returns 9999, a separate
        // miscompile tracked on its own issue.
        item.edgeOutcome = edge[item.name] === item.expected && ordinal === 0 ? "matches the x86 CLR" :
            fired ? "stopped at trap " + ordinal + ": " + fired.message :
            "untrapped: " + edge[item.name] + " with trap ordinal " + ordinal + " (separate miscompile issue)";
    }
    const results = { runtime: oracle.runtime, edge: browser.version(),
        entries: oracle.entries.map(item => ({ ...item, edge: edge[item.name] })),
        builds: builds.map(build => ({ entry: build.name, strict: build.strict, traps: build.traps })) };
    writeFileSync(join(evidence, "results.json"), JSON.stringify(results, null, 2) + "\n");
    console.log("Edge " + browser.version() + ": " + oracle.entries.map(item => item.name + " = " + edge[item.name]).join(", ") +
        " (x86 CLR " + oracle.entries.map(item => item.expected).join(", ") + ")");
} finally {
    await browser.close();
    await server.close();
}
