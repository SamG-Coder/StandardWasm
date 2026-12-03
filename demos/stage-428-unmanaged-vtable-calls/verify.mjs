import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 428 (#448 phase 2, #329 lane C2, decision 0148): unmanaged calli over ABI words. A COM object
// implemented with [UnmanagedCallersOnly] vtable slots is called through `delegate* unmanaged[Stdcall]`
// (guest slots), and a managed delegate's native pointer is called the same way (a host token, through the
// host back into the delegate). The x86 CLR runs the same DLL as the oracle; Edge runs it through the
// Stage 74 host and must return its values.
const stage = join(root, "demos", "stage-428-unmanaged-vtable-calls");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "unmanaged-vtable-calls");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixturePath = join(stage, "Fixture", "bin", "Release", "net10.0", "UnmanagedVtableCalls.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixturePath]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const compiler = readFileSync(compilerPath);
const images = oracle.files.map(path => readFileSync(path));

async function exercise(compilerBytes, images, cases, instantiateManagedModule) {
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
    const parts = cases.map(({ name, row }) => {
        const bytes = encoder.encode(name), record = new Uint8Array(8 + bytes.length);
        const view = new DataView(record.buffer);
        view.setUint32(0, row, true);
        view.setUint32(4, bytes.length, true);
        record.set(bytes, 8);
        return record;
    });
    const manifest = new Uint8Array(parts.reduce((size, part) => size + part.length, 0));
    let at = 0;
    for (const part of parts) { manifest.set(part, at); at += part.length; }
    const capacity = 1 << 23;
    const output = tool.CreateBytes(capacity), diagnostic = tool.CreateDiagnostic();
    const count = tool.CompileBundleDetailed(upload(packed), upload(manifest), output, diagnostic);
    if (count < 1 || count > capacity)
        throw Error("Fixture compilation " + count + " at " + [0, 1, 2].map(i => tool.ReadDiagnostic(diagnostic, i)));
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name)
        .filter(name => /^standardwasm:(native-call|callbacks)\//.test(name));
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe");
    return { imports, results: cases.map(({ name }) => String(guest[name]())) };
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
    const edge = await page.evaluate(async ({ source, cases, paths }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), cases, instantiateManagedModule);
    }, { source: exercise.toString(), cases: oracle.cases.map(({ name, row }) => ({ name, row })), paths: [...assets.keys()] });
    for (const [index, test] of oracle.cases.entries())
        assert.equal(edge.results[index], test.expected, test.name + " matches the x86 CLR");
    assert.ok(edge.imports.some(name => name.startsWith("standardwasm:native-call/stdcall:")),
        "the delegate pointer call reaches the host through a native-call import");
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), runtime: oracle.runtime, edge: browser.version(), imports: edge.imports,
        results: oracle.cases.map((test, index) => ({ name: test.name, value: edge.results[index] }))
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " matched " + oracle.cases.length + " unmanaged vtable-call results from the x86 CLR " +
        oracle.runtime + " (guest COM slots through delegate* unmanaged[Stdcall], the platform convention, a delegate pointer through the host).");
} finally {
    await browser.close();
    await server.close();
}
