import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Stage 902 (#329 milestone, #232): IFormattable.ToString(format, provider) on a boxed enum formats as Enum does, through
// the synthesized per-enum formatters: null or empty is G, one letter of G/D/X/F in either case is that format, anything
// else throws Enum's FormatException. Every kernel must match the x86 CLR in Edge.
const stageName = "stage-902-boxed-enum-formattable";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "BoxedEnumFormattable.dll");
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

// Convert.ToX(object) reaches CoreLib methods this compiler does not support yet (String's IConvertible parsing), so each
// kernel is a trapping build (decision 0180): an unsupported method is a trap that fails the kernel only if it runs.
// Every kernel must return the CLR's value, so none of its own path may reach a trap.
const warnings = compiler.CreateTrapWarnings(4096), messages = compiler.CreateBytes(1 << 22);
const kernels = oracle.cases.map(test => {
    const length = compiler.CompileBundleTrapping(bundle, entry(test.row), output, location, warnings, messages);
    assert.ok(length > 0 && length <= capacity, test.name + " trapping build (status " + length + " at " + diagnostic() + ")");
    return { name: test.name, expected: test.expected, module: Array.from({ length }, (_, i) => compiler.ReadByte(output, i)) };
});

async function runInPage(kernels) {
    const results = [];
    for (const kernel of kernels) {
        const module = await WebAssembly.compile(new Uint8Array(kernel.module));
        const imports = {};
        // Native frame slots live in an imported linear memory. A trapping build of CoreLib's start-up also imports
        // host functions (BCryptGenRandom); a kernel that calls one fails, since the stub throws.
        for (const entry of WebAssembly.Module.imports(module)) {
            const host = (imports[entry.module] ??= {});
            if (entry.kind === "memory") host[entry.name] = new WebAssembly.Memory({ initial: 1 });
            else if (entry.kind === "function") host[entry.name] = () => { throw Error("host import " + entry.name + " called"); };
            else throw Error("unexpected import " + entry.module + "!" + entry.name);
        }
        try { results.push(String((await WebAssembly.instantiate(module, imports)).exports.run())); }
        catch (error) { results.push("trapped: " + (error.message ?? error)); }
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
        " boxed enum IFormattable kernels.");
} finally { await browser.close(); }
