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

// Stage 818: at an IConvertible member that System.Enum implements as its underlying value's (ToInt32 here), an enum box
// takes the underlying primitive's arm, so ConvertibleReceiver's site has no trap and its enum receiver matches the CLR.
// Its strict build still stops, in the String arm's parsing closure outside the fixture. Stage 900: ObjectText's root
// ToString sends the enum box to its synthesized formatter, so that site has no trap either and compiles strictly.
const enumConverted = name => name === "ConvertibleReceiver" || name === "ObjectText";
const sites = oracle.sites.map(site => {
    // Strict: a located -2 in the site's own method, at its callvirt (an enum-handled site may compile, or stop outside it).
    const strictStatus = compiler.CompileBundleDetailed(bundle, entry(site.row), output, location);
    if (!enumConverted(site.name)) assert.equal(strictStatus, -2, site.name + " strict status");
    const strict = diagnostic();
    if (!enumConverted(site.name)) assert.deepEqual(strict.slice(0, 2), [0, site.row], site.name + " strict location");
    // Trapping: the dispatch site in this method is a site trap. Swarm G4 (Stage 784): an IConvertible site also has a
    // String arm, whose String.ToInt32 closure (number parsing, culture data) adds method traps elsewhere in CoreLib;
    // none of them is in this fixture, and no receiver below reaches one.
    const warnings = compiler.CreateTrapWarnings(4096);
    const messages = compiler.CreateBytes(1 << 20);
    const length = compiler.CompileBundleTrapping(bundle, entry(site.row), output, location, warnings, messages);
    assert.ok(length > 0 && length <= capacity, site.name + " trapping build returned " + length + " at " + diagnostic());
    const count = compiler.ReadWarning(warnings, 0);
    let ordinal = 0, message = "", offset = 0, fixtureTraps = 0;
    for (let t = 0; t < count; t++) {
        const record = [1, 2, 3, 4, 5].map(j => compiler.ReadWarning(warnings, t * 6 + j));
        const size = compiler.ReadWarning(warnings, t * 6 + 6);
        // A GetType()-table trap (decision 0196 amendment) records method row 0; only method and site traps count here.
        if (record[0] === 0 && record[1] !== 0) fixtureTraps++;
        if (record[2] === 0 && record[3] === site.row && record[4] === strict[2]) {
            assert.equal(ordinal, 0, site.name + " has one site trap");
            ordinal = t + 1;
            message = String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, offset + k)));
        }
        offset += size;
    }
    if (enumConverted(site.name))
    {
        assert.equal(fixtureTraps, 0, site.name + " has no method or site trap in the fixture");
        return { name: site.name, values: site.values, module: readModule(length), strict, message: "", ordinal: 0 };
    }
    assert.ok(ordinal > 0, site.name + "'s trap is the strict -2's call site");
    assert.equal(fixtureTraps, 1, site.name + " has no other method or site trap in the fixture");
    assert.match(message, /for some receiver types \(StandardWasm status -2\)/u, site.name + " trap message");
    console.log(site.name + ": strict -2 at IL_" + strict[2].toString(16).padStart(4, "0") + "; trapping build " + length +
        " bytes, trap " + ordinal + " of " + count + ": " + message);
    return { name: site.name, values: site.values, module: readModule(length), strict, message, ordinal };
});

async function runInPage(kernels, sites) {
    // Native frame slots live in an imported linear memory.
    async function instantiate(bytes) {
        const module = await WebAssembly.compile(new Uint8Array(bytes));
        const imports = {};
        for (const entry of WebAssembly.Module.imports(module)) {
            // Swarm G4 (Stage 784): ConvertibleReceiver's String arm brings String.ToInt32's closure, whose host calls
            // (random seeds, hashing, native globalization) no receiver here reaches. Each stub names itself if called.
            if (entry.kind === "function")
                (imports[entry.module] ??= {})[entry.name] = () => { throw Error("host import " + entry.module + "!" + entry.name + " called"); };
            else if (entry.kind === "memory") (imports[entry.module] ??= {})[entry.name] = new WebAssembly.Memory({ initial: 1 });
            else throw Error("unexpected import " + entry.module + "!" + entry.name);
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
            // A module with no trap (Stage 900's ObjectText) exports no "\0trapMethod" global.
            values.push({ value, trap: exports["\0trapMethod"]?.value ?? 0 });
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
        if (enumConverted(site.name))
            assert.deepEqual(edge.sites[i][3], { value: String(site.values[3]), trap: 0 },
                site.name + "(3), the enum receiver, matches the CLR (Stage 818 conversion, Stage 900 formatter)");
        else
            assert.deepEqual(edge.sites[i][3], { value: "trap", trap: site.ordinal },
                site.name + "(3), the enum receiver, stops at its site's trap " + site.ordinal + " (the CLR returns " + site.values[3] + ")");
    });
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, edge: browser.version(),
        kernels: kernels.map((kernel, i) => ({ name: kernel.name, clr: kernel.expected, edge: edge.kernels[i] })),
        sites: sites.map((site, i) => ({ name: site.name, strict: site.strict, trap: site.message, clr: site.values, edge: edge.sites[i] }))
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " matched the x86 CLR " + oracle.runtime + " for " + kernels.length +
        " comparer kernels and every non-enum receiver at " + sites.length + " sites; both enum receivers matched (Stage 818 conversion, Stage 900 formatter).");
} finally { await browser.close(); }
