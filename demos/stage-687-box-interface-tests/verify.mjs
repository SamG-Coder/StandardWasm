import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 687 (#329 milestone, #232): `box !!0; isinst I` for a closed value type T, as DefaultInterpolatedStringHandler.
// AppendFormatted<T> tests `value is IFormattable`. It folds to the answer the CLR's JIT computes (the box when T
// implements I, else null), both before a branch and when the result is kept. Every kernel must match the x86 CLR in
// Edge without reaching a trap.
const stageName = "stage-687-box-interface-tests";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "BoxInterfaceTests.dll");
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

// Trapping builds (decision 0180): interpolation reaches CoreLib formatting sites other lanes still diagnose. No method
// trap may be in the fixture itself (assembly 0), only dispatcher site traps for uncovered receivers, and in Edge every
// kernel must return the CLR's value without reaching a trap.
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
        // A dispatcher site trap (decision 0196) fires only for a receiver type the site does not cover; reaching it
        // in Edge still fails the kernel below.
        const siteTrap = /cannot dispatch the virtual call .* for some receiver types/u.test(traps[traps.length - 1]);
        if (field(0) === 0 && field(1) !== 0 && !siteTrap) own.push(field(1) + " at IL " + field(4) + ": " + traps[traps.length - 1]);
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
    kernels.forEach((kernel, i) => {
        const fired = edge[i].trap ? kernel.traps[edge[i].trap - 1] : "";
        assert.deepEqual(edge[i], { value: kernel.expected, trap: 0 },
            kernel.name + " matches the CLR without reaching a trap" + (fired ? " (reached " + fired + ")" : ""));
    });
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, edge: browser.version(),
        kernels: kernels.map((kernel, i) => ({ name: kernel.name, clr: kernel.expected, edge: edge[i].value,
            trap: edge[i].trap ? kernel.traps[edge[i].trap - 1] : null }))
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " matched the x86 CLR " + oracle.runtime + " for " + kernels.length + " boxed interface test kernels.");
} finally {
    await browser.close();
    await server.close();
}
