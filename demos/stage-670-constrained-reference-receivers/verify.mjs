import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Stage 670 (#329 milestone, #232): `constrained. T callvirt M` with a reference type T and an M without
// arguments, where the receiver address is not the straight-line `ldarga; constrained.` form: a `ref T`
// parameter, or CoreLib's ObjectEqualityComparer<T>.GetHashCode, which keeps its address across a branch.
// ECMA-335 III.2.1 dereferences the address and makes an ordinary callvirt. Every kernel compiles strictly
// and must match the x86 CLR in Edge, a null reference included.
const stageName = "stage-670-constrained-reference-receivers";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "ConstrainedReferenceReceivers.dll");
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

const kernels = oracle.cases.map(test => {
    const length = compiler.CompileBundleDetailed(bundle, entry(test.row), output, location);
    assert.ok(length > 0 && length <= capacity, test.name + " compiles strictly (status " + length + " at " + diagnostic() + ")");
    return { name: test.name, expected: test.expected, module: Array.from({ length }, (_, i) => compiler.ReadByte(output, i)) };
});

async function runInPage(kernels) {
    const results = [];
    for (const kernel of kernels) {
        const module = await WebAssembly.compile(new Uint8Array(kernel.module));
        const imports = {};
        // Native frame slots live in an imported linear memory.
        for (const entry of WebAssembly.Module.imports(module)) {
            if (entry.kind !== "memory") throw Error("unexpected import " + entry.module + "!" + entry.name);
            (imports[entry.module] ??= {})[entry.name] = new WebAssembly.Memory({ initial: 1 });
        }
        results.push(String((await WebAssembly.instantiate(module, imports)).exports.run()));
    }
    return results;
}

const browser = await chromium.launch({ channel: "msedge" }); // headless: no desktop window
try {
    const page = await browser.newPage();
    const edge = await page.evaluate(async ({ kernels, source }) => (0, eval)("(" + source + ")")(kernels),
        { kernels, source: runInPage.toString() });
    kernels.forEach((kernel, i) => assert.equal(edge[i], kernel.expected, kernel.name + " matches the CLR"));
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, edge: browser.version(),
        kernels: kernels.map((kernel, i) => ({ name: kernel.name, clr: kernel.expected, edge: edge[i] }))
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " matched the x86 CLR " + oracle.runtime + " for " + kernels.length +
        " constrained reference-receiver kernels.");
} finally { await browser.close(); }
