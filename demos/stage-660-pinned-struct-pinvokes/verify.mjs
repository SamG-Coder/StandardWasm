import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Stage 660 (#329 lane C2, decision 0186's struct amendment): a pinned `ref`, `in` or `out` struct
// parameter lent to one P/Invoke. LibraryImport stubs and CsWin32 friendly overloads pin the struct
// (`fixed (MSG* p = &msg)`) and pass its pointer; Wasm GC storage has no linear address, so the thunk
// receives a shadow-stack copy of exactly one T that is published back before managed IL resumes.
// The x86 CLR runs the fixture against the real kernel32. Edge runs each kernel with
// scripts/native-imports.mjs as the registry and must return the CLR's values.
const stage = join(root, "demos", "stage-660-pinned-struct-pinvokes");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "pinned-struct-pinvokes");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "net10.0", "PinnedStructs.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const files = [compilerPath, ...oracle.files].map(path => readFileSync(path));
const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");

async function runCases(compiler, images, cases, host) {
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
    const registry = { ...host.windowsScalars, ...host.windowsPointers, ...host.windowsClock };
    const results = [];
    for (const test of cases) {
        const bytes = new Uint8Array(11);
        new DataView(bytes.buffer).setUint32(0, test.row, true);
        bytes[4] = 3;
        bytes.set([0x72, 0x75, 0x6e], 8);
        const status = build.CompileBundleDetailed(bundle, upload(bytes), output, location);
        const diagnostic = [0, 1, 2].map(i => build.ReadDiagnostic(location, i));
        if (test.rejected) {
            if (status !== -2) throw Error(test.name + " must stay diagnosed (-2) but returned " + status);
            results.push({ name: test.name, status, diagnostic });
            continue;
        }
        if (status < 1 || status > capacity) throw Error(test.name + " returned " + status + " at " + diagnostic);
        const code = Uint8Array.from({ length: status }, (_, i) => build.ReadByte(output, i));
        const module = await WebAssembly.compile(code);
        const memory = new WebAssembly.Memory({ initial: 1 });
        const state = { system: 0, pinvoke: 0, memory };
        const imports = host.nativeImports(module, registry, state);
        // CsWin32's SetLastError wrapper reaches Marshal's last-error group; it shares the registry's state,
        // so a failing kernel32 entry's error is what Marshal.GetLastPInvokeError reports.
        if (WebAssembly.Module.imports(module).some(entry => entry.module === "standardwasm:win32"))
            imports["standardwasm:win32"] = {
                getLastSystemError: () => state.system, setLastSystemError: value => { state.system = value | 0; },
                getLastPInvokeError: () => state.pinvoke, setLastPInvokeError: value => { state.pinvoke = value | 0; }
            };
        const lent = WebAssembly.Module.imports(module).some(entry =>
            entry.module === "standardwasm:resources" && entry.name === "memory" && entry.kind === "memory");
        if (lent) imports["standardwasm:resources"] = { memory };
        const instance = await WebAssembly.instantiate(module, imports);
        let value;
        try { value = String(instance.exports.run()); }
        catch (error) { throw Error(test.name + " trapped: " + error.message); }
        if (value !== test.expected) throw Error(test.name + " returned " + value + ", the CLR " + test.expected);
        results.push({ name: test.name, value });
    }
    return results;
}

const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const registry = readFileSync(join(root, "scripts", "native-imports.mjs"));
    await page.route("http://127.0.0.1/**", route => {
        const path = new URL(route.request().url()).pathname;
        if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
        if (path === "/native-imports.mjs") return route.fulfill({ contentType: "text/javascript", body: registry });
        return route.fulfill({ contentType: "application/octet-stream", body: files[Number(path.slice(1))] });
    });
    await page.goto("http://127.0.0.1/");
    const edge = await page.evaluate(async ({ cases, count, source }) => {
        const host = await import("/native-imports.mjs");
        const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
        return (0, eval)("(" + source + ")")(bytes[0], bytes.slice(1), cases, host);
    }, { cases: oracle.cases, count: files.length, source: runCases.toString() });
    assert.equal(edge.length, oracle.cases.length);
    const values = edge.filter(result => result.value !== undefined).length;
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(files[0]), runtime: oracle.runtime, edge: browser.version(), results: edge
    }, null, 2) + "\n");
    console.log("Edge " + browser.version() + " matched " + values + " pinned-struct P/Invoke results from the x86 CLR " +
        oracle.runtime + " (out, in and ref struct pins lent to kernel32 and ucrtbase, a class field and an array " +
        "element); " + (edge.length - values) + " escaping pin stays diagnosed.");
} finally {
    await browser.close();
}
