import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";

// Stage 762 (decision 0221): instruction-level traps. Probe.Changing has a common path that compiles and two rare
// branches that pass `ref` to fields of a native struct, an unsupported operation. Strict compilation keeps the first
// located -2. CompileBundleTrapping traps each rare instruction instead of the whole method: the common path must
// match the x86 CLR in Edge, and each rare branch must stop at its own trap, named in "\0trapMethod". CallsWhole
// reaches a callee unsupported as a whole (pc -1), which stays decision 0180's method trap.
const stageName = "stage-762-instruction-traps";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });
const oraclePath = join(evidence, "oracle.json");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle/Oracle.csproj"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));
const hex = (value, digits) => value.toString(16).toUpperCase().padStart(digits, "0");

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

// Instruction traps are opt-in (decision 0221 amendment). `methods` lists the MethodDef rows of this assembly (bundle index 0)
// that take them; null allows every method.
function allowlist(methods) {
    const list = compiler.CreateTrapAllowlist(methods ? methods.length : 0);
    compiler.SetTrapAllowlist(list, 0, methods ? methods.length : -1);
    (methods ?? []).forEach((method, i) => {
        compiler.SetTrapAllowlist(list, 1 + 2 * i, 0);
        compiler.SetTrapAllowlist(list, 2 + 2 * i, method);
    });
    return list;
}

function trapping(row, methods = null) {
    const warnings = compiler.CreateTrapWarnings(16);
    const messages = compiler.CreateBytes(1 << 14);
    const length = compiler.CompileBundleTrappingWithInstructionTraps(bundle, entry(row), output, location, warnings, messages,
        allowlist(methods));
    assert.ok(length > 0 && length <= capacity, "trapping build of row " + row + " returned " + length + " at " + diagnostic());
    const count = compiler.ReadWarning(warnings, 0);
    const traps = [];
    let at = 0;
    for (let i = 0; i < count; i++) {
        const record = [1, 2, 3, 4, 5, 6].map(j => compiler.ReadWarning(warnings, 6 * i + j));
        const message = String.fromCharCode(...Array.from({ length: record[5] }, (_, k) => compiler.ReadByte(messages, at + k)));
        at += record[5];
        traps.push({ record: record.slice(0, 5), message });
    }
    return { module: readModule(length), traps };
}

// Strict: the first unsupported instruction of Changing is a located -2 there.
const row = oracle.changing.row;
assert.equal(compiler.CompileBundleDetailed(bundle, entry(row), output, location), -2, "strict Changing");
const strict = diagnostic();
assert.deepEqual(strict.slice(0, 2), [0, row], "the strict -2 is located in Changing");
assert.ok(strict[2] >= 0, "the strict -2 names an instruction");

// Trapping: one instruction trap per rare branch, the first at the strict site; no method trap.
const changing = trapping(row);
const method = "'InstructionTraps.Probe::Changing' (" + oracle.assemblyName + ", MethodDef 0x" + hex(0x06000000 | row, 8) + ")";
assert.equal(changing.traps.length, 2, "two instruction traps: " + JSON.stringify(changing.traps));
changing.traps.forEach(({ record, message }, i) => {
    assert.deepEqual(record.slice(0, 4), [0, row, 0, row], "trap " + (i + 1) + " names Changing as method and site");
    assert.equal(message, "StandardWasm traps at IL_" + hex(record[4], 4) + " of " + method +
        ", an unsupported operation (StandardWasm status -2). The method runs until it reaches that instruction.");
});
assert.equal(changing.traps[0].record[4], strict[2], "trap 1 is at the strict site");
assert.ok(changing.traps[1].record[4] > strict[2], "trap 2 is the later rare branch");

// An allowlist naming Changing gives it the same instruction traps; one naming only another method, and the plain
// CompileBundleTrapping, leave Changing a whole-method trap (decision 0180).
const listed = trapping(row, [row]);
assert.deepEqual(listed.traps.map(trap => trap.record), changing.traps.map(trap => trap.record), "an allowlist naming Changing");
for (const [name, traps] of [["an allowlist without Changing", trapping(row, [oracle.whole.row]).traps], ["the plain trapping build", (() => {
    const warnings = compiler.CreateTrapWarnings(16), messages = compiler.CreateBytes(1 << 14);
    const length = compiler.CompileBundleTrapping(bundle, entry(row), output, location, warnings, messages);
    assert.ok(length > 0, "plain trapping build returned " + length);
    return Array.from({ length: compiler.ReadWarning(warnings, 0) }, (_, i) => ({ record: [1, 2, 3, 4, 5].map(j => compiler.ReadWarning(warnings, 6 * i + j)) }));
})()]]) {
    assert.equal(traps.length, 1, name + " records one trap");
    assert.deepEqual(traps[0].record, [0, row, 0, row, strict[2]], name + " traps Changing as a whole at its strict site");
}

// A callee unsupported as a whole stays a method trap.
const whole = trapping(oracle.whole.row);
assert.equal(whole.traps.length, 1, "one method trap: " + JSON.stringify(whole.traps));
assert.ok(whole.traps[0].message.startsWith("StandardWasm cannot compile 'InstructionTraps.Probe::Whole'") &&
    whole.traps[0].message.includes("is unsupported as a whole"), whole.traps[0].message);

async function runInPage(changing, whole) {
    const results = {};
    const attempt = (exports, argument) => {
        try { return { value: exports.run(argument), trap: exports["\0trapMethod"].value }; }
        catch (error) {
            return { error: error instanceof WebAssembly.RuntimeError ? "trap" : error instanceof WebAssembly.Exception ? "managed" : String(error),
                trap: exports["\0trapMethod"].value };
        }
    };
    // A fresh instance per call, so each run starts with no trap recorded and its own statics. The stackalloc
    // frame imports the shared linear memory; any other import would be unexpected here.
    const fresh = async bytes => {
        const module = await WebAssembly.compile(new Uint8Array(bytes));
        const imports = {};
        for (const entry of WebAssembly.Module.imports(module)) {
            if (entry.kind !== "memory") throw Error("unexpected import " + entry.module + "!" + entry.name);
            (imports[entry.module] ??= {})[entry.name] = new WebAssembly.Memory({ initial: 1 });
        }
        return (await WebAssembly.instantiate(module, imports)).exports;
    };
    for (const argument of [0, 1, 7, 8]) results["changing" + argument] = attempt(await fresh(changing), argument);
    for (const argument of [0, 1]) results["whole" + argument] = attempt(await fresh(whole), argument);
    return results;
}

const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const edge = await page.evaluate(async ({ changing, whole, source }) => (0, eval)("(" + source + ")")(changing, whole),
        { changing: changing.module, whole: whole.module, source: runInPage.toString() });
    assert.deepEqual(edge.changing0, { value: oracle.changing.common[0], trap: 0 }, "Changing(0) matches the CLR");
    assert.deepEqual(edge.changing1, { value: oracle.changing.common[1], trap: 0 }, "Changing(1) matches the CLR");
    assert.deepEqual(edge.changing7, { error: "trap", trap: 1 }, "Changing(7) stops at trap 1 (the CLR returns " + oracle.changing.rare7 + ")");
    assert.deepEqual(edge.changing8, { error: "trap", trap: 2 }, "Changing(8) stops at trap 2 (the CLR returns " + oracle.changing.rare8 + ")");
    assert.deepEqual(edge.whole0, { value: oracle.whole.common, trap: 0 }, "CallsWhole(0) matches the CLR");
    assert.deepEqual(edge.whole1, { error: "managed", trap: 1 }, "CallsWhole(1) throws the method trap's InvalidProgramException");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ runtime: oracle.runtime, edge: browser.version(),
        strict, changingTraps: changing.traps, wholeTraps: whole.traps, results: edge }, null, 2) + "\n");
    console.log("Edge " + browser.version() + ": Changing's common path and CallsWhole(0) matched the x86 CLR " + oracle.runtime +
        "; the rare branches stopped at instruction traps IL_" + hex(changing.traps[0].record[4], 4) + " and IL_" +
        hex(changing.traps[1].record[4], 4) + ", and the whole-method callee stayed a method trap.");
} finally { await browser.close(); }
