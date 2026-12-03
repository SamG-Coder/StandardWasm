import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Stage 646 (#329 lane C2): MemberInfo.MemberType on runtime Type descriptors (decision 0188), from the
// WinForms trapping build's Type.FilterNameImpl trap. Every kernel compiles strictly and must return the x86
// CLR's value in Edge: top-level, nested, generic, enum and array descriptors, descriptors widened to
// MemberInfo, CoreLib's own Type.FilterName, and a null receiver.
const stageName = "stage-646-reflection-member-kinds";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "MemberKinds.dll");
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
const readModule = length => Array.from({ length }, (_, i) => compiler.ReadByte(output, i));

const kernels = oracle.cases.map(test => {
    const length = compiler.CompileBundleDetailed(bundle, entry(test.row), output, location);
    assert.ok(length > 0 && length <= capacity, test.name + " compiles strictly (status " + length + " at " + diagnostic() + ")");
    return { name: test.name, expected: test.expected, module: readModule(length) };
});

async function runInPage(kernels) {
    // Native frame slots live in an imported linear memory.
    async function instantiate(bytes) {
        const module = await WebAssembly.compile(new Uint8Array(bytes));
        const imports = {};
        for (const entry of WebAssembly.Module.imports(module)) {
            if (entry.kind !== "memory") throw Error("unexpected import " + entry.module + "!" + entry.name);
            (imports[entry.module] ??= {})[entry.name] = new WebAssembly.Memory({ initial: 1 });
        }
        return (await WebAssembly.instantiate(module, imports)).exports;
    }
    const results = [];
    for (const kernel of kernels) results.push(String((await instantiate(kernel.module)).run()));
    return results;
}

const browser = await chromium.launch({ channel: "msedge" });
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
        " MemberType kernels: " + kernels.map(kernel => kernel.name + "=" + kernel.expected).join(", "));
} finally { await browser.close(); }
