import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Stage 755 (#329 lane A): a boxed List<T>.Enumerator passed where IEnumerator is expected (WinForms'
// ToolStripPanelRowControlCollection.GetEnumerator) has no representation, because interface dispatch on a boxed struct
// is not supported. The call is a located -2 that a trapping build turns into a run-time trap (decision 0180); it was
// -1 (malformed) and ended the native WinForms build. Since Stage 696 (swarm G4) the boxed argument verifies and dispatches,
// so every kernel matches the x86 CLR; the Reject* path remains for any future diagnosed shape.
const stage = join(root, "demos", "stage-755-boxed-interface-arguments");
const compiler = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compiler)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "boxed-interface-arguments");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "BoxedInterfaceArguments.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const files = [compiler, ...oracle.files].map(path => readFileSync(path));

async function runCases(compiler, images, cases) {
    const { instance: { exports: build } } = await WebAssembly.instantiate(compiler);
    const capacity = 1 << 22;
    const output = build.CreateBytes(capacity);
    const location = build.CreateDiagnostic();
    function upload(bytes) {
        const array = build.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) build.SetByte(array, i, bytes[i]);
        return array;
    }
    const parts = images.map(image => new Uint8Array(image));
    const packed = new Uint8Array(parts.reduce((size, part) => size + 4 + part.length, 0));
    let offset = 0;
    for (const part of parts) {
        new DataView(packed.buffer).setUint32(offset, part.length, true);
        packed.set(part, offset + 4);
        offset += 4 + part.length;
    }
    const bundle = upload(packed);
    const results = [];
    for (const test of cases) {
        const bytes = new Uint8Array(11);
        new DataView(bytes.buffer).setUint32(0, test.row, true);
        bytes[4] = 3;
        bytes.set([0x72, 0x75, 0x6e], 8);
        const status = build.CompileBundleDetailed(bundle, upload(bytes), output, location);
        if (test.rejected) {
            if (status !== -2) throw Error(test.name + " must be diagnosed (-2) but returned " + status);
            // A trapping build (decision 0180) turns the -2 into a trap whose message names the byref field.
            const warnings = build.CreateTrapWarnings(16), messages = build.CreateBytes(1 << 14);
            const length = build.CompileBundleTrapping(bundle, upload(bytes), output, location, warnings, messages);
            if (length < 1) throw Error(test.name + " trapping build returned " + length);
            let at = 0, named = false;
            for (let i = 0; i < build.ReadWarning(warnings, 0); i++) {
                const size = build.ReadWarning(warnings, 1 + 6 * i + 5);
                const text = String.fromCharCode(...Array.from({ length: size }, (_, k) => build.ReadByte(messages, at + k)));
                at += size;
                if (text.includes("'BoxedInterfaceArguments.Kernels::Wrap'") && text.includes("uses an unsupported operation at IL_")) named = true;
            }
            // Every Reject kernel reaches Wrap, whose boxed enumerator argument must be a located trap.
            if (!named) throw Error(test.name + ": no trap names Kernels::Wrap at its boxed argument");
            results.push({ name: test.name, value: "diagnosed; Kernels::Wrap traps" });
            continue;
        }
        if (status < 1 || status > capacity)
            throw Error(test.name + " returned " + status + " at " + [0, 1, 2].map(i => build.ReadDiagnostic(location, i)));
        const code = Uint8Array.from({ length: status }, (_, i) => build.ReadByte(output, i));
        const module = await WebAssembly.compile(code);
        // A module that needs linear memory imports it; nothing else may be imported.
        const imports = {};
        for (const entry of WebAssembly.Module.imports(module)) {
            if (entry.kind !== "memory") throw Error(test.name + " imports " + entry.module + "!" + entry.name);
            (imports[entry.module] ??= {})[entry.name] = new WebAssembly.Memory({ initial: 1 });
        }
        const instance = await WebAssembly.instantiate(module, imports);
        let value;
        try { value = String(instance.exports.run()); }
        catch (error) { throw Error(test.name + " trapped: " + error.message); }
        if (value !== test.expected) throw Error(test.name + " returned " + value + ", the CLR " + test.expected);
        results.push({ name: test.name, value });
    }
    return results;
}

const node = await runCases(files[0], files.slice(1), oracle.cases);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    await page.route("http://127.0.0.1/**", route => {
        const path = new URL(route.request().url()).pathname;
        if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
        return route.fulfill({ contentType: "application/octet-stream", body: files[Number(path.slice(1))] });
    });
    await page.goto("http://127.0.0.1/");
    const edge = await page.evaluate(async ({ cases, count, source }) => {
        const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
        return (0, eval)("(" + source + ")")(bytes[0], bytes.slice(1), cases);
    }, { cases: oracle.cases, count: files.length, source: runCases.toString() });
    assert.deepEqual(edge, node);
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, node: process.version, edge: browser.version(), results: node
    }, null, 2) + "\n");
    console.log("Node " + process.version + " and Edge " + browser.version() + " matched " + node.length +
        " boxed-interface results from the x86 CLR " + oracle.runtime +
        " (a class enumerator, and a boxed List<T>.Enumerator passed as IEnumerator since Stage 696).");
} finally { await browser.close(); }
