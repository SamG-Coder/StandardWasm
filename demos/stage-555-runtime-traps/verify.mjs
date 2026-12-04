import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";

// Stage 555 (decision 0180): located run-time traps. One ordinary library, one method the
// compiler cannot lower (TypedReference). Strict compilation keeps the located -2. The opt-in
// CompileBundleTrapping builds every entry anyway: supported entries return the x86 CLR's values
// in Edge, and a call of the unsupported method throws InvalidProgramException. Its message, which
// names the method, its assembly and token, and the IL offset, is checked in the build's trap
// summary and as the UTF-16 literal the stub throws. The build prints its trap summary.
const stageName = "stage-555-runtime-traps";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });
const oraclePath = join(evidence, "oracle.json");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle/Oracle.csproj"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));
const { trap } = oracle;
const hex = (value, digits) => value.toString(16).toUpperCase().padStart(digits, "0");
const expectedMessage = "StandardWasm cannot compile 'RuntimeTraps.Probe::Unsupported' (" + trap.assemblyName +
    ", MethodDef 0x" + hex(0x06000000 | trap.row, 8) + ") uses an unsupported operation at IL_" + hex(trap.offset, 4) +
    " (StandardWasm status -2). The method fails on every call.";

const compilerBytes = readFileSync(process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm"));
const { instance: { exports: compiler } } = await WebAssembly.instantiate(compilerBytes);
const upload = bytes => {
    const array = compiler.CreateBytes(bytes.length);
    for (let i = 0; i < bytes.length; i++) compiler.SetByte(array, i, bytes[i]);
    return array;
};
const images = [oracle.assembly, ...oracle.dependencies].map(path => readFileSync(path));
const packed = Buffer.concat(images.flatMap(image => {
    const header = Buffer.alloc(4);
    header.writeUInt32LE(image.length);
    return [header, image];
}));
const bundle = upload(packed);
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
const readModule = length => Uint8Array.from({ length }, (_, i) => compiler.ReadByte(output, i));

// Strict mode: the caller of the unsupported method stays a build failure located in it.
const strict = compiler.CompileBundleDetailed(bundle, entry(trap.callerRow), output, location);
assert.equal(strict, -2, "strict CallsUnsupported");
assert.deepEqual(diagnostic(), [0, trap.row, trap.offset], "strict location");

// Trapping mode, per entry, with the build summary the host prints.
const warnings = compiler.CreateTrapWarnings(64);
const messages = compiler.CreateBytes(1 << 16);
function buildTrapping(name, row) {
    const length = compiler.CompileBundleTrapping(bundle, entry(row), output, location, warnings, messages);
    if (length < 1 || length > capacity) throw Error(name + ": trapping build returned " + length + " at " + diagnostic());
    const count = compiler.ReadWarning(warnings, 0);
    const traps = [];
    let at = 0;
    for (let i = 0; i < count; i++) {
        const field = j => compiler.ReadWarning(warnings, 1 + 6 * i + j);
        const size = field(5);
        const text = String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, at + k)));
        at += size;
        traps.push({ assembly: field(0), methodDef: field(1), site: [field(2), field(3), field(4)], message: text });
    }
    console.log(name + ": built " + length + " bytes with " + count + " trapped method(s)" +
        traps.map(item => "\n  trap " + item.assembly + "#" + item.methodDef + " at " + item.site.join(":") + ": " + item.message).join(""));
    return { name, row, bytes: Array.from(readModule(length)), traps };
}
const builds = [
    ...oracle.supported.map(item => buildTrapping(item.name, item.row)),
    buildTrapping("CallsUnsupported", trap.callerRow),
    buildTrapping("TrapKind", trap.kindRow),
];
// A CoreLib Unsafe JIT placeholder reached by a call UnsafeCalls does not lower (Unsafe.AreSame) becomes a trap. Its
// message names the compiled instantiation (Stage 903), such as `Unsafe::AreSame<System.Int32>`.
const sameLocation = buildTrapping("SameLocation", oracle.sameLocation.row);
const placeholder = sameLocation.traps.findIndex(item => /^StandardWasm cannot compile 'System\.Runtime\.CompilerServices\.Unsafe::AreSame(<[^']*>)?' \(System\.Private\.CoreLib, MethodDef 0x06[0-9A-F]{6}\) uses an unsupported operation at IL_0000 /.test(item.message));
assert.ok(placeholder >= 0, "SameLocation traps CoreLib's Unsafe.AreSame placeholder: " + sameLocation.traps.map(item => item.message).join(" | "));
builds.push(sameLocation);
assert.equal(builds[0].traps.length, 0, "Supported reaches no unsupported method");
for (const build of builds.slice(1).filter(build => build.name !== "SameLocation")) {
    assert.deepEqual(build.traps.map(item => [item.assembly, item.methodDef, ...item.site]),
        [[0, trap.row, 0, trap.row, trap.offset]], build.name + " traps exactly Probe.Unsupported");
    assert.equal(build.traps[0].message, expectedMessage, build.name + " trap message");
    // The stub's ldstr operand: the exact message as a UTF-16 literal in the module it throws from.
    assert.ok(Buffer.from(build.bytes).includes(Buffer.from(expectedMessage, "utf16le")), build.name + " embeds the message");
}

async function runInPage(builds, supported) {
    const instances = {};
    for (const build of builds) {
        const module = await WebAssembly.compile(new Uint8Array(build.bytes));
        if (WebAssembly.Module.imports(module).length) throw Error(build.name + " should import nothing");
        instances[build.name] = (await WebAssembly.instantiate(module)).exports;
    }
    const results = {};
    // Decision 0180: "\0trapMethod" holds the ordinal + 1 of the trap a run hit last (0: none).
    const lastTrap = name => instances[name]["\0trapMethod"]?.value ?? null;
    for (const item of supported) {
        results[item.name] = instances[item.name].run(...item.inputs);
        results[item.name + ".trap"] = lastTrap(item.name);
    }
    try {
        results.CallsUnsupported = "returned " + instances.CallsUnsupported.run(4);
    } catch (error) {
        // A managed exception reaches the host on the object tag; a Wasm trap would not.
        results.CallsUnsupported = error instanceof WebAssembly.Exception ? "managed exception" : "trap: " + error;
    }
    results["CallsUnsupported.trap"] = lastTrap("CallsUnsupported");
    results.TrapKind = instances.TrapKind.run();
    try {
        results.SameLocation = "returned " + instances.SameLocation.run();
    } catch (error) {
        results.SameLocation = error instanceof WebAssembly.Exception ? "managed exception" : "trap: " + error;
    }
    results["SameLocation.trap"] = lastTrap("SameLocation");
    return results;
}

const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const edge = await page.evaluate(async ({ builds, supported, source }) =>
        (0, eval)("(" + source + ")")(builds, supported), { builds, supported: oracle.supported, source: runInPage.toString() });
    for (const item of oracle.supported) assert.equal(edge[item.name], item.expected, item.name + " matches the CLR");
    // Supported has no trap stub, so no global; SupportedBeside has one that never fired.
    assert.equal(edge["Supported.trap"], null, "Supported exports no trap global");
    assert.equal(edge["SupportedBeside.trap"], 0, "SupportedBeside(0) fires no trap");
    assert.equal(edge["CallsUnsupported.trap"], 1, "the host names trap 1 (Probe.Unsupported) as the one that fired");
    assert.equal(edge.CallsUnsupported, "managed exception", "CallsUnsupported throws a managed exception (the CLR returns " + oracle.clrUnsupported + ")");
    assert.equal(edge.TrapKind, 1, "the trap throws InvalidProgramException");
    assert.equal(edge.SameLocation, "managed exception", "SameLocation throws at the Unsafe.AreSame trap (the CLR returns " + oracle.sameLocation.clr + ")");
    assert.equal(edge["SameLocation.trap"], placeholder + 1, "the host names the Unsafe.AreSame trap as the one that fired");
    const results = { runtime: oracle.runtime, edge: browser.version(), strict: { status: strict, location: [0, trap.row, trap.offset] },
        supported: oracle.supported.map(item => ({ ...item, edge: edge[item.name] })),
        unsupported: { clr: oracle.clrUnsupported, edge: edge.CallsUnsupported, exceptionKind: edge.TrapKind, message: expectedMessage },
        traps: builds.map(build => ({ entry: build.name, traps: build.traps })) };
    writeFileSync(join(evidence, "results.json"), JSON.stringify(results, null, 2) + "\n");
    console.log("Edge " + browser.version() + ": " + oracle.supported.length + " supported entries matched the x86 CLR; " +
        "the unsupported call threw InvalidProgramException: " + expectedMessage);
} finally { await browser.close(); }
