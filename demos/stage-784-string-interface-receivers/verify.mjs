import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { withLaunchPage } from "../../scripts/launch-page.mjs";
import { instantiateManagedModule } from "../stage-74-executable-entry/resource-host.mjs";

// Stage 784 (#232, swarm G4): a string at an interface call site (IConvertible, IEquatable<string>, IEnumerable<char>)
// dispatches to String's own implementation. Interface sites used to have no String arm, so a string fell through to the
// dispatcher's unreachable even in strict mode (AppContextConfigHelper.GetInt16Config @128 on the WinForms startup
// trace). The kernels compile with run-time traps (decision 0180), as the WinForms startup does: String's conversion
// bodies reach CoreLib culture data these kernels never run. Node and Edge must return the x86 CLR's values; a
// string used to reach the dispatcher's unreachable instead.
const stage = join(root, "demos", "stage-784-string-interface-receivers");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "string-interface-receivers");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "StringInterfaceReceivers.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const images = oracle.files.map(path => readFileSync(path));

// Runs in Node and, from its source text, in Edge. images[0] is the fixture; the resource host sees the images in
// the bundle's order.
async function exercise(compilerBytes, images, cases, instantiate) {
    const { instance: { exports: tool } } = await WebAssembly.instantiate(compilerBytes);
    function upload(bytes) {
        const array = tool.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) tool.SetByte(array, i, bytes[i]);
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
    const bundle = upload(packed), capacity = 1 << 22, output = tool.CreateBytes(capacity);
    const results = [];
    for (const test of cases) {
        const entry = new Uint8Array(11);
        new DataView(entry.buffer).setUint32(0, test.row, true);
        entry[4] = 3;
        entry.set([0x72, 0x75, 0x6e], 8);
        const location = tool.CreateDiagnostic(), warnings = tool.CreateTrapWarnings(1024), messages = tool.CreateBytes(1 << 18);
        const status = tool.CompileBundleTrapping(bundle, upload(entry), output, location, warnings, messages);
        if (status < 1 || status > capacity)
            throw Error(test.name + " returned " + status + " at " + [0, 1, 2].map(i => tool.ReadDiagnostic(location, i)));
        // Each trap is (assembly, MethodDef row, site assembly, site row, site IL offset, message length).
        // Assembly 0 is the fixture. Its interface sites can keep a site trap for receivers that stay unsupported there
        // (decision 0196: boxed enums at IConvertible sites); the string receivers below must still return the CLR's values.
        const count = tool.ReadWarning(warnings, 0), trapped = [];
        for (let t = 0; t < count; t++)
            if (tool.ReadWarning(warnings, 1 + t * 6) === 0) trapped.push(tool.ReadWarning(warnings, 2 + t * 6));
        const module = await WebAssembly.compile(Uint8Array.from({ length: status }, (_, i) => tool.ReadByte(output, i)));
        const instance = await instantiate(module, tool, parts.map(bytes => ({ bytes })), {}, null, null, () => {});
        results.push({ name: test.name, value: String((instance.instance ?? instance).exports.run()), trapped });
    }
    return results;
}

function check(results, where) {
    assert.equal(results.length, oracle.cases.length);
    for (const [index, test] of oracle.cases.entries()) {
        const result = results[index];
        assert.equal(result.value, test.expected, where + " " + test.name + " returned " + result.value + ", the CLR " + test.expected);
    }
    return results.map(({ name, value, trapped }) => ({ name, value, traps: trapped.length }));
}

const compiler = readFileSync(compilerPath);
const node = check(await exercise(compiler, images, oracle.cases, instantiateManagedModule), "Node");
await withLaunchPage(compilerPath, null, async (page, browser) => {
    const edge = check(await page.evaluate(async ({ source, images, cases }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const response = await fetch("/StandardWasm.Compiler.wasm");
        if (!response.ok) throw Error("Could not load the compiler");
        return (0, eval)("(" + source + ")")(await response.arrayBuffer(), images.map(image => new Uint8Array(image)), cases,
            instantiateManagedModule);
    }, { source: exercise.toString(), images: images.map(image => [...image]), cases: oracle.cases }), "Edge");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        runtime: oracle.runtime, clrProcess: oracle.process, node: process.version, edge: browser.version(), nodeResults: node,
        edgeResults: edge
    }, null, 2) + "\n");
    console.log("Node " + process.version + " and Edge " + browser.version() + " matched " + edge.length +
        " string interface-receiver results from the x86 CLR " + oracle.runtime + " (IConvertible as GetInt16Config tests it, " +
        "IEquatable<string> and IEnumerable<char> without a cast, a site shared with an int box and a class).");
});
