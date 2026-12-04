import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Shared runner for the lane D GDI stages (380-389, issue #330, decision 0116).
//
// The x86 CLR runs every public static long kernel of GdiFixture.Kernels against the real gdi32
// and user32; its results are the oracle. Edge compiles the same DLL with the self-hosted
// compiler and runs each kernel with demos/stage-74-executable-entry/gdi-host.mjs as the
// decision 0083 registry, and must return the same value. Pixel kernels return a hash of
// GetDIBits output, so tolerance is 0. On a mismatch the runner writes the browser's last
// GetDIBits pixels next to the CLR's and reports the first differing pixels.
//
// browserExpected names kernels whose browser result deliberately differs from the CLR's, such
// as an entry the host leaves unimplemented (a located EntryPointNotFoundException).
// framework is the fixture's target folder: netstandard2.1 when a kernel needs ReadOnlySpan<char>.
export async function runGdiStage({ stage, fixture, assemblyFile, browserExpected = {}, summary, framework = "netstandard2.0" }) {
    const stageDirectory = join(root, "demos", stage);
    const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
    if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler with npm test first.");
    const output = join(root, "artifacts", stage);
    mkdirSync(output, { recursive: true });
    const evidence = mkdtempSync(join(output, "run-"));

    run("dotnet", ["build", "-c", "Release", join(stageDirectory, fixture)]);
    const dll = join(stageDirectory, fixture, "bin", "Release", framework, assemblyFile);
    const oracleProject = join(root, "demos", "stage-380-gdi-device-contexts", "Oracle");
    runOn32BitClr(wasm32Runtime(), oracleProject, join(oracleProject, "bin", "Release", "net10.0", "GdiOracle.dll"), [evidence, dll]);
    const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
    assert.equal(oracle.process, "X86");
    const files = [compilerPath, ...oracle.files].map(path => readFileSync(path));
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    for (const name of Object.keys(browserExpected))
        assert.ok(oracle.cases.some(test => test.name === name), "browserExpected names an unknown kernel " + name);
    const cases = oracle.cases.map(test => ({ ...test, expected: browserExpected[test.name] ?? test.expected }));

    const hostDirectory = join(root, "demos", "stage-74-executable-entry");
    const modules = {
        "/native-imports.mjs": join(root, "scripts", "native-imports.mjs"),
        "/host/gdi-host.mjs": join(hostDirectory, "gdi-host.mjs"),
        "/host/gdi-backend-canvas.mjs": join(hostDirectory, "gdi-backend-canvas.mjs"),
        "/host/gdi-region.mjs": join(hostDirectory, "gdi-region.mjs"),
        "/host/text-host.mjs": join(hostDirectory, "text-host.mjs"),
        "/host/gdi-font-metrics.json": join(hostDirectory, "gdi-font-metrics.json"),
        "/host/gdi-glyphs.mjs": join(hostDirectory, "gdi-glyphs.mjs"),
        "/host/gdi-glyphs.json": join(hostDirectory, "gdi-glyphs.json"),
        "/host/gdi-drawtext.mjs": join(hostDirectory, "gdi-drawtext.mjs"),
        "/host/uxtheme-host.mjs": join(hostDirectory, "uxtheme-host.mjs"),
        "/host/uxtheme-aero.json": join(hostDirectory, "uxtheme-aero.json")
    };
    const browser = await chromium.launch({ channel: "msedge" });
    try {
        const page = await browser.newPage();
        await page.route("http://127.0.0.1/**", route => {
            const path = new URL(route.request().url()).pathname;
            if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
            if (Object.hasOwn(modules, path))
                return route.fulfill({ contentType: path.endsWith(".json") ? "application/json" : "text/javascript", body: readFileSync(modules[path]) });
            return route.fulfill({ contentType: "application/octet-stream", body: files[Number(path.slice(1))] });
        });
        await page.goto("http://127.0.0.1/");
        const results = await page.evaluate(async ({ cases, count }) => {
            const native = await import("/native-imports.mjs");
            const { createGdiHost } = await import("/host/gdi-host.mjs");
            const { createUxThemeHost } = await import("/host/uxtheme-host.mjs");
            const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
            const { instance: { exports: build } } = await WebAssembly.instantiate(bytes[0]);
            const capacity = 1 << 22;
            const output = build.CreateBytes(capacity);
            const location = build.CreateDiagnostic();
            function upload(data) {
                const array = build.CreateBytes(data.length);
                for (let i = 0; i < data.length; i++) build.SetByte(array, i, data[i]);
                return array;
            }
            const parts = bytes.slice(1).map(image => new Uint8Array(image));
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
                const request = new Uint8Array(11);
                new DataView(request.buffer).setUint32(0, test.row, true);
                request[4] = 3;
                request.set([0x72, 0x75, 0x6e], 8);
                const status = build.CompileBundleDetailed(bundle, upload(request), output, location);
                const diagnostic = [0, 1, 2].map(i => build.ReadDiagnostic(location, i));
                if (status < 1 || status > capacity) { results.push({ name: test.name, compileStatus: status, diagnostic }); continue; }
                const code = Uint8Array.from({ length: status }, (_, i) => build.ReadByte(output, i));
                const module = await WebAssembly.compile(code);
                // A fresh GDI host, memory and last-error state per kernel: one launch each.
                const gdi = createGdiHost();
                const uxtheme = createUxThemeHost({ gdi });
                const memory = new WebAssembly.Memory({ initial: 1 });
                const state = { system: 0, pinvoke: 0, memory };
                const imports = native.nativeImports(module, { ...native.windowsScalars, ...gdi.registry, ...uxtheme.registry }, state);
                if (WebAssembly.Module.imports(module).some(entry => entry.module === "standardwasm:resources" && entry.name === "memory"))
                    imports["standardwasm:resources"] = { memory };
                const instance = await WebAssembly.instantiate(module, imports);
                let value;
                try { value = String(instance.exports.run()); } catch (error) { value = "threw " + error; }
                const pixels = gdi.debug.lastDIBits;
                results.push({ name: test.name, value, imports: native.nativeEntries(module).map(entry => entry.key),
                    pixels: value === test.expected || !pixels ? undefined : { width: pixels.width, height: pixels.height, pixels: Array.from(pixels.pixels) } });
            }
            return results;
        }, { cases, count: files.length });

        const failures = [];
        for (const [index, result] of results.entries()) {
            const test = cases[index];
            if (result.value === test.expected) continue;
            let detail = result.compileStatus !== undefined ? "compile status " + result.compileStatus + " at " + result.diagnostic
                : "returned " + result.value + ", expected " + test.expected;
            const reference = join(evidence, test.name + ".pixels.json");
            if (result.pixels && existsSync(reference)) {
                const windows = JSON.parse(readFileSync(reference, "utf8"));
                writeFileSync(join(evidence, test.name + ".browser.json"), JSON.stringify(result.pixels));
                const differing = [];
                windows.pixels.forEach((pixel, i) => {
                    if (((pixel >>> 0) !== (result.pixels.pixels[i] >>> 0)) && differing.length < 12)
                        differing.push(`(${i % windows.width},${Math.floor(i / windows.width)}) windows ${(pixel >>> 0).toString(16)} browser ${(result.pixels.pixels[i] >>> 0).toString(16)}`);
                });
                detail += "; first differing pixels: " + differing.join(", ");
            }
            failures.push(test.name + ": " + detail);
        }
        writeFileSync(join(evidence, "results.json"), JSON.stringify({
            compiler: { path: compilerPath, sha256: sha256(files[0]) }, fixture: sha256(files[1]), runtime: oracle.runtime,
            windows: oracle.windows, clrProcess: oracle.process, edge: browser.version(),
            results: results.map(({ pixels, ...rest }) => rest), failures
        }, null, 2) + "\n");
        if (failures.length) throw Error(failures.length + " of " + cases.length + " kernels differ from Windows (evidence in " + evidence + "):\n  " + failures.join("\n  "));
        console.log("Compiler SHA-256 " + sha256(files[0]) + ".");
        console.log("Edge " + browser.version() + " matched " + cases.length + " kernels with the x86 CLR " + oracle.runtime +
            " on Windows " + oracle.windows + ": " + summary + ".");
        return { results, evidence };
    } finally { await browser.close(); }
}
