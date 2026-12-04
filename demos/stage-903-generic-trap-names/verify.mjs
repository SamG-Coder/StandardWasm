import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Stage 903 (#329 milestone, #232; coordinator: a trap on GenericEqualityComparer`1::Equals was really
// GenericEqualityComparer<nuint>): a trapping build's message names the generic instantiation it compiled, its closed
// declaring type's arguments and its own method arguments, as the census report and the runtime trap text show it.
// Each kernel reaches an unsupported operation in a generic method; Edge must stop at that method's trap, whose message
// names the instantiation exactly.
const stageName = "stage-903-generic-trap-names";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "GenericTrapNames.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");

// The instantiation each kernel's trap must name (MethodDef rows are the fixture's).
const expectedNames = {
    ClassMethod: "'GenericTrapNames.Holder`1<System.UIntPtr>::Reference' (GenericTrapNames, MethodDef 0x",
    GenericMethod: "'GenericTrapNames.Kernels::Make<System.Int32>' (GenericTrapNames, MethodDef 0x",
    NestedArguments: "'GenericTrapNames.Holder`1<System.Collections.Generic.List`1<System.String[]>>::Reference' (GenericTrapNames, MethodDef 0x"
};

const compilerBytes = readFileSync(process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm"));
const { instance: { exports: compiler } } = await WebAssembly.instantiate(compilerBytes);
const upload = bytes => {
    const array = compiler.CreateBytes(bytes.length);
    for (let i = 0; i < bytes.length; i++) compiler.SetByte(array, i, bytes[i]);
    return array;
};
const bundle = upload(Buffer.concat(oracle.files.map(path => readFileSync(path)).flatMap(image => {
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

const kernels = oracle.cases.map(test => {
    const warnings = compiler.CreateTrapWarnings(256), messages = compiler.CreateBytes(1 << 16);
    const length = compiler.CompileBundleTrapping(bundle, entry(test.row), output, location, warnings, messages);
    assert.ok(length > 0 && length <= capacity, test.name + " trapping build returned " + length);
    const count = compiler.ReadWarning(warnings, 0);
    let offset = 0, ordinal = 0, message = "";
    for (let t = 0; t < count; t++) {
        const size = compiler.ReadWarning(warnings, t * 6 + 6);
        const text = String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, offset + k)));
        if (text.includes(expectedNames[test.name])) { assert.equal(ordinal, 0, test.name + " has one matching trap"); ordinal = t + 1; message = text; }
        offset += size;
    }
    assert.ok(ordinal > 0, test.name + ": no trap names " + expectedNames[test.name]);
    console.log(test.name + ": trap " + ordinal + ": " + message);
    return { name: test.name, clr: test.expected, ordinal, message, module: Array.from({ length }, (_, i) => compiler.ReadByte(output, i)) };
});

async function runInPage(kernels) {
    const results = [];
    for (const kernel of kernels) {
        const module = await WebAssembly.compile(new Uint8Array(kernel.module));
        const imports = {};
        for (const entry of WebAssembly.Module.imports(module)) {
            const host = (imports[entry.module] ??= {});
            if (entry.kind === "memory") host[entry.name] = new WebAssembly.Memory({ initial: 1 });
            else if (entry.kind === "function") host[entry.name] = () => { throw Error("host import " + entry.name + " called"); };
            else throw Error("unexpected import " + entry.module + "!" + entry.name);
        }
        const exports = (await WebAssembly.instantiate(module, imports)).exports;
        let value;
        try { value = String(exports.run()); }
        // A method trap (decision 0180) throws InvalidProgramException as a managed exception, recording its ordinal.
        catch (error) {
            value = error instanceof WebAssembly.RuntimeError ? "trap" : error instanceof WebAssembly.Exception ? "managed" : "other: " + error;
        }
        results.push({ value, trap: exports["\0trapMethod"]?.value ?? 0 });
    }
    return results;
}

const browser = await chromium.launch({ channel: "msedge" }); // headless: no desktop window
try {
    const page = await browser.newPage();
    const edge = await page.evaluate(async ({ kernels, source }) => (0, eval)("(" + source + ")")(kernels),
        { kernels: kernels.map(({ name, module }) => ({ name, module })), source: runInPage.toString() });
    kernels.forEach((kernel, i) => assert.deepEqual(edge[i], { value: "managed", trap: kernel.ordinal },
        kernel.name + " stops at the trap naming its instantiation (the CLR returns " + kernel.clr + ")"));
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, edge: browser.version(),
        kernels: kernels.map((kernel, i) => ({ name: kernel.name, clr: kernel.clr, trap: kernel.message, edge: edge[i] }))
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + ": " + kernels.length +
        " generic kernels stopped at the traps naming their instantiations.");
} finally { await browser.close(); }
