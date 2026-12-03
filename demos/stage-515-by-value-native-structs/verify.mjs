import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 515 (#329 lane C2, decision 0174): by-value structs passed to native imports as the words of their
// x86 bytes. user32 PtInRect takes a POINT, oleaut32 VarR8FromCy and VarCyCmp take 8-byte CYs declared in
// several shapes, and UIAutomationCore UiaRaiseAutomationPropertyChangedEvent takes two CsWin32 VARIANTs, as
// WinForms calls it. The x86 CLR runs the same DLL against Windows as the oracle; Edge runs it through the
// Stage 74 host and must return its values. Reject* kernels must stay diagnosed (status -2).
const stage = join(root, "demos", "stage-515-by-value-native-structs");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "by-value-native-structs");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixturePath = join(stage, "Fixture", "bin", "Release", "net10.0", "NativeStructWords.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixturePath]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const compiler = readFileSync(compilerPath);
const images = oracle.files.map(path => readFileSync(path));
const accepted = oracle.cases.filter(test => !test.rejected), rejected = oracle.cases.filter(test => test.rejected);

async function exercise(compilerBytes, images, cases, rejectedCases, instantiateManagedModule) {
    const { instance: { exports: tool } } = await WebAssembly.instantiate(compilerBytes);
    const encoder = new TextEncoder();
    function upload(bytes) {
        const target = tool.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) tool.SetByte(target, i, bytes[i]);
        return target;
    }
    const packed = new Uint8Array(images.reduce((size, image) => size + 4 + image.length, 0));
    let offset = 0;
    for (const image of images) {
        new DataView(packed.buffer).setUint32(offset, image.length, true);
        packed.set(image, offset + 4);
        offset += 4 + image.length;
    }
    const bundle = upload(packed);
    function manifest(list) {
        const parts = list.map(({ name, row }) => {
            const bytes = encoder.encode(name), record = new Uint8Array(8 + bytes.length);
            const view = new DataView(record.buffer);
            view.setUint32(0, row, true);
            view.setUint32(4, bytes.length, true);
            record.set(bytes, 8);
            return record;
        });
        const result = new Uint8Array(parts.reduce((size, part) => size + part.length, 0));
        let at = 0;
        for (const part of parts) { result.set(part, at); at += part.length; }
        return upload(result);
    }
    const capacity = 1 << 23;
    const output = tool.CreateBytes(capacity), diagnostic = tool.CreateDiagnostic();
    const statuses = rejectedCases.map(test => tool.CompileBundleDetailed(bundle, manifest([test]), output, diagnostic));
    const count = tool.CompileBundleDetailed(bundle, manifest(cases), output, diagnostic);
    if (count < 1 || count > capacity)
        throw Error("Fixture compilation " + count + " at " + [0, 1, 2].map(i => tool.ReadDiagnostic(diagnostic, i)));
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).filter(({ module }) => module.startsWith("native:"))
        .map(({ module, name }) => module + "/" + name);
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe");
    return { imports, statuses, results: cases.map(({ name }) => String(guest[name]())) };
}

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const assets = new Map(images.map((bytes, i) => ["/image-" + i + ".dll", bytes]));
    await page.route("**/*.dll", route => {
        const bytes = assets.get(new URL(route.request().url()).pathname);
        return bytes ? route.fulfill({ body: bytes, contentType: "application/octet-stream" }) : route.continue();
    });
    await page.goto(server.url);
    const edge = await page.evaluate(async ({ source, cases, rejectedCases, paths }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), cases, rejectedCases, instantiateManagedModule);
    }, {
        source: exercise.toString(), paths: [...assets.keys()],
        cases: accepted.map(({ name, row }) => ({ name, row })), rejectedCases: rejected.map(({ name, row }) => ({ name, row }))
    });
    for (const [index, test] of accepted.entries())
        assert.equal(edge.results[index], test.expected, test.name + " matches the x86 CLR");
    for (const [index, test] of rejected.entries())
        assert.equal(edge.statuses[index], -2, test.name + " stays diagnosed");
    // A VARIANT is four i32 words: (provider, id, 4 + 4 words) on x86.
    assert.ok(edge.imports.some(name => /uiautomationcore.*\/UiaRaiseAutomationPropertyChangedEvent$/i.test(name)),
        "the VARIANT entry is imported");
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), runtime: oracle.runtime, edge: browser.version(), imports: edge.imports,
        results: accepted.map((test, index) => ({ name: test.name, value: edge.results[index] })),
        rejected: rejected.map((test, index) => ({ name: test.name, status: edge.statuses[index] }))
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " matched " + accepted.length + " by-value native struct results from the x86 CLR " +
        oracle.runtime + " (POINT, CY shapes, CsWin32 VARIANT); " + rejected.length + " marshalled or non-empty values stay diagnosed.");
} finally {
    await browser.close();
    await server.close();
}
