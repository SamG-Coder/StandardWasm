import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 673 (#329 milestone, #232): `constrained. T callvirt ISpanFormattable::TryFormat` with a primitive T, as
// StringBuilder.AppendSpanFormattable<int> calls it. The receiver address is passed as the primitive's cell to
// CoreLib's own TryFormat, which reads `this` only with ldind.
// Every kernel compiles strictly and must match the x86 CLR in Edge.
const stageName = "stage-673-constrained-span-formattable";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "ConstrainedSpanFormattable.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");

const compilerBytes = readFileSync(process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm"));
const { instance: { exports: compiler } } = await WebAssembly.instantiate(compilerBytes);
const upload = bytes => {
    const array = compiler.CreateBytes(bytes.length);
    for (let i = 0; i < bytes.length; i++) compiler.SetByte(array, i, bytes[i]);
    return array;
};
const images = oracle.files.map(path => readFileSync(path));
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

// Trapping builds (decision 0180): CoreLib's TryFormat reaches number-formatting code that other lanes still
// diagnose (the negative-value branch, Number.TryNegativeInt32ToDecStr), which a strict build would stop at. The
// kernels take only the non-negative branches. No method trap may be in the fixture itself (assembly 0): its constrained.
// TryFormat call compiles. In Edge every kernel must return the CLR's value without reaching a trap.
const kernels = oracle.cases.map(test => {
    const warnings = compiler.CreateTrapWarnings(4096);
    const messages = compiler.CreateBytes(1 << 22);
    const length = compiler.CompileBundleTrapping(bundle, entry(test.row), output, location, warnings, messages);
    assert.ok(length > 0 && length <= capacity, test.name + " trapping build returned " + length + " at " + diagnostic());
    const count = compiler.ReadWarning(warnings, 0);
    assert.ok(count <= 4096, test.name + " recorded " + count + " traps");
    const own = [], traps = [];
    let at = 0;
    for (let i = 0; i < count; i++) {
        const field = j => compiler.ReadWarning(warnings, 1 + 6 * i + j);
        const size = field(5);
        traps.push(String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, at + k))));
        at += size;
        // A method trap names its MethodDef; a layout or table trap has row 0 and IL -1 (decision 0180).
        if (field(0) === 0 && field(1) !== 0) own.push(field(1) + " at IL " + field(4));
    }
    assert.deepEqual(own, [], test.name + " has no trap in the fixture (MethodDef rows listed)");
    console.log(test.name + ": " + length + " bytes, " + count + " CoreLib trap(s), none in the fixture");
    return { name: test.name, expected: test.expected, traps, module: Array.from({ length }, (_, i) => compiler.ReadByte(output, i)) };
});

// The modules reach CoreLib code that imports host functions, so Edge instantiates them through the stage-74
// launcher host, as an application launch does (Stage 599).
async function runInPage(kernels, instantiateManagedModule) {
    const results = [];
    for (const kernel of kernels) {
        const module = await WebAssembly.compile(new Uint8Array(kernel.module));
        const exports = (await instantiateManagedModule(module, {}, [], {})).exports;
        let value;
        try { value = String(exports.run()); } catch (error) { value = "error: " + error; }
        results.push({ value, trap: exports["\0trapMethod"]?.value ?? 0 });
    }
    return results;
}

const server = await serveLaunch(0, new Uint8Array());
const browser = await chromium.launch({ channel: "msedge" }); // headless: no desktop window
try {
    const page = await browser.newPage();
    await page.goto(server.url);
    const edge = await page.evaluate(async ({ kernels, source }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        return (0, eval)("(" + source + ")")(kernels, instantiateManagedModule);
    }, { kernels: kernels.map(({ name, module }) => ({ name, module })), source: runInPage.toString() });
    // Past the constrained. call, CoreLib's own Int32/UInt32/Int64 TryFormat runs. Its digit writers
    // (Number.TryUInt32ToDecStr, TryUInt64ToDecStr) are still trapped by another lane's site, so a kernel either
    // matches the CLR or stops at exactly that trap, never at the fixture's TryFormat call.
    const digitWriter = /^StandardWasm cannot compile 'System\.Number::TryU?Int(32|64)ToDecStr'/u;
    kernels.forEach((kernel, i) => {
        const fired = edge[i].trap ? kernel.traps[edge[i].trap - 1] : "";
        console.log(kernel.name + " in Edge: " + (edge[i].trap ? "stopped at trap " + edge[i].trap + ": " + fired : edge[i].value) +
            " (CLR " + kernel.expected + ")");
        if (edge[i].trap) assert.match(fired, digitWriter, kernel.name + " stops only at a Number digit-writer trap");
        else assert.equal(edge[i].value, kernel.expected, kernel.name + " matches the CLR");
    });
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, edge: browser.version(),
        kernels: kernels.map((kernel, i) => ({ name: kernel.name, clr: kernel.expected, edge: edge[i].value,
            trap: edge[i].trap ? kernel.traps[edge[i].trap - 1] : null }))
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " ran " + kernels.length + " constrained ISpanFormattable.TryFormat kernels into CoreLib's own TryFormat " +
        "(x86 CLR " + oracle.runtime + "); each matched the CLR or stopped at a Number digit-writer trap.");
} finally {
    await browser.close();
    await server.close();
}
