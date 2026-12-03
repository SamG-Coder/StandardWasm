import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Stage 643 (#329 lane C2): dispatch receivers from the WinForms trapping build's dispatcher traps.
// - Kernels: contravariant comparer dispatch beside array comparers compiles strictly and matches the x86 CLR.
// - Receivers: with an enum box in reach, an interface slot that enums implement (IConvertible) and the root
//   Object.ToString stay a located -2 strictly. The trapping build keeps every other receiver's case: Edge must
//   match the CLR for a class, a String and primitive boxes, and only the enum receiver reaches the site's trap.
const stageName = "stage-643-dispatch-receivers";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "DispatchReceivers.dll");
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

const sites = oracle.sites.map(site => {
    // Strict: a located -2 in the site's own method, at its callvirt.
    assert.equal(compiler.CompileBundleDetailed(bundle, entry(site.row), output, location), -2, site.name + " strict status");
    const strict = diagnostic();
    assert.deepEqual(strict.slice(0, 2), [0, site.row], site.name + " strict location");
    // Trapping: exactly one trap, the dispatch site in this method.
    const warnings = compiler.CreateTrapWarnings(16);
    const messages = compiler.CreateBytes(1 << 14);
    const length = compiler.CompileBundleTrapping(bundle, entry(site.row), output, location, warnings, messages);
    assert.ok(length > 0 && length <= capacity, site.name + " trapping build returned " + length + " at " + diagnostic());
    const count = compiler.ReadWarning(warnings, 0);
    const record = [1, 2, 3, 4, 5].map(j => compiler.ReadWarning(warnings, j));
    const size = compiler.ReadWarning(warnings, 6);
    const message = String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, k)));
    assert.equal(count, 1, site.name + " has one trap");
    assert.deepEqual(record.slice(2), [0, site.row, strict[2]], site.name + "'s trap is the strict -2's call site");
    assert.match(message, /for some receiver types \(StandardWasm status -2\)/u, site.name + " trap message");
    console.log(site.name + ": strict -2 at IL_" + strict[2].toString(16).padStart(4, "0") + "; trapping build " + length +
        " bytes, trap 1: " + message);
    return { name: site.name, values: site.values, module: readModule(length), strict, message };
});

async function runInPage(kernels, sites) {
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
    const results = { kernels: [], sites: [] };
    for (const kernel of kernels) results.kernels.push(String((await instantiate(kernel.module)).run()));
    for (const site of sites) {
        const values = [];
        for (let which = 0; which < 4; which++) {
            // A fresh instance per receiver keeps "\0trapMethod" per call.
            const exports = await instantiate(site.module);
            let value;
            try {
                value = String(exports.run(which));
            } catch (error) {
                // A dispatch trap is a Wasm trap (RuntimeError), which managed handlers cannot catch.
                value = error instanceof WebAssembly.RuntimeError ? "trap" : "other: " + error;
            }
            values.push({ value, trap: exports["\0trapMethod"].value });
        }
        results.sites.push(values);
    }
    return results;
}

const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const edge = await page.evaluate(async ({ kernels, sites, source }) => (0, eval)("(" + source + ")")(kernels, sites),
        { kernels, sites, source: runInPage.toString() });
    kernels.forEach((kernel, i) => assert.equal(edge.kernels[i], kernel.expected, kernel.name + " matches the CLR"));
    sites.forEach((site, i) => {
        for (let which = 0; which < 3; which++)
            assert.deepEqual(edge.sites[i][which], { value: String(site.values[which]), trap: 0 },
                site.name + "(" + which + ") matches the CLR without a trap");
        assert.deepEqual(edge.sites[i][3], { value: "trap", trap: 1 },
            site.name + "(3), the enum receiver, stops at trap 1 (the CLR returns " + site.values[3] + ")");
    });
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, edge: browser.version(),
        kernels: kernels.map((kernel, i) => ({ name: kernel.name, clr: kernel.expected, edge: edge.kernels[i] })),
        sites: sites.map((site, i) => ({ name: site.name, strict: site.strict, trap: site.message, clr: site.values, edge: edge.sites[i] }))
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " matched the x86 CLR " + oracle.runtime + " for " + kernels.length +
        " comparer kernels and every non-enum receiver at " + sites.length + " sites; each enum receiver stopped at its site's trap.");
} finally { await browser.close(); }
