import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 519 (#329 lane C2, decision 0208): Marshal.GetExceptionForHR and ThrowExceptionForHR without a runtime. The
// compiler gives Marshal.GetExceptionForHRInternal a body that asks the host's recorded table
// (hresult-exceptions.mjs) for the exception type, message and HResult. The x86 CLR runs the same DLL as the oracle;
// Edge runs it through the Stage 74 host and must return its values.
const stage = join(root, "demos", "stage-519-exceptions-for-hresults");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "exceptions-for-hresults");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixturePath = join(stage, "Fixture", "bin", "Release", "net10.0", "HResultExceptions.dll");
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
    // Trapping mode (decision 0180): methods the newly bound exception types reach statically but these kernels never
    // run, such as the SearchValues constructor on lane G's trap list, become located traps instead of build stops.
    // Any kernel that reached one would trap and fail the comparison.
    const warnings = tool.CreateTrapWarnings(64), messages = tool.CreateBytes(1 << 16);
    const count = tool.CompileBundleTrapping(bundle, manifest(cases), output, diagnostic, warnings, messages);
    if (count < 1 || count > capacity)
        throw Error("Fixture compilation " + count + " at " + [0, 1, 2].map(i => tool.ReadDiagnostic(diagnostic, i)));
    const traps = Array.from({ length: tool.ReadWarning(warnings, 0) }, (_, i) =>
        [0, 1, 2, 3, 4].map(j => tool.ReadWarning(warnings, 1 + 6 * i + j)).join(":"));
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).filter(({ module }) => module.startsWith("native:"))
        .map(({ module, name }) => module + "/" + name);
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe");
    return { imports, statuses, traps, results: cases.map(({ name }) => String(guest[name]())) };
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
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), runtime: oracle.runtime, edge: browser.version(), imports: edge.imports,
        results: accepted.map((test, index) => ({ name: test.name, value: edge.results[index] })),
        rejected: rejected.map((test, index) => ({ name: test.name, status: edge.statuses[index] })), traps: edge.traps
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " matched " + accepted.length + " GetExceptionForHR results from the x86 CLR " +
        oracle.runtime + " (mapped types, system messages, COMException texts, E_FAIL, a bare code, S_OK, ThrowExceptionForHR); " +
        edge.traps.length + " unreached methods built as traps.");
} finally {
    await browser.close();
    await server.close();
}
