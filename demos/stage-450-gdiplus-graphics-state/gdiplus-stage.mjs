import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { basename, join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Shared runner for the lane D2 GDI+ stages (450-454, lane D2 of #329, decision 0135), derived
// from lane D's Stage 380 runner.
//
// The x86 CLR runs every public static long kernel of GdiFixture.Kernels against the real
// gdiplus, gdi32 and user32. Its results are the oracle, and every kernel draws only into memory
// DCs. Edge compiles the same DLL with the self-hosted compiler. It runs each kernel with
// gdiplus-host.mjs over gdi-host.mjs as the decision 0083 registry, and must return the same
// value.
//
// Exact kernels mix the GetDIBits pixel hash into their result, so their tolerance is 0.
// `tolerances` names the kernels whose pixels decision 0135 compares with a measured tolerance:
// { kernel: { delta, outliers } }. Every pixel's channels must lie within `delta` of Windows,
// except at most `outliers` pixels, which may differ arbitrarily. Those kernels return only their status hash, and the runner compares the GetDIBits
// pixels the CLR and Edge captured. On a mismatch the runner writes the browser's pixels next to
// the CLR's and reports the first differing pixels.
//
// browserExpected names kernels whose browser result deliberately differs from the CLR's, such as
// a parameter combination the host reports as unimplemented (a named host error).
//
// extensions lists GDI+ host extension modules in demos/stage-74-executable-entry (file name and
// export, for example { file: "gdiplus-text.mjs", export: "createGdiplusText" }). They are passed
// to createGdiplusHost({ extensions }). registries lists other host modules whose export returns
// { registry } (decision 0083 entries of other DLLs, such as memory-streams.mjs's shlwapi entry),
// merged into each kernel's imports. assets lists the further host files they import.
// framework is the fixture's target (netstandard2.0 unless a stage needs net10.0, such as Stage 518's
// [UnmanagedCallersOnly] IStream, or net10.0-windows for Stage 640's System.Drawing). oracle names another oracle
// project ({ project, dll }, relative to the repository) that writes the same oracle.json, for a fixture the
// Stage 380 oracle can't load (Stage 640 needs the Windows Desktop runtime). expectedStops names kernels that must
// not compile yet: { kernel: { assembly, methodDef, il } }, the located -2 the build must report (the assembly by
// file name). A kernel that stops elsewhere, or now compiles, fails the stage, so the record moves with the compiler. Every kernel gets guest callbacks (decision 0148), bound after instantiation, so
// the host can call a guest COM object's vtable (decision 0207).
export async function runGdiPlusStage({ stage, fixture, assemblyFile, browserExpected = {}, tolerances = {}, summary,
    extensions = [], registries = [], assets = [], framework = "netstandard2.0", oracle: oracleOption, expectedStops = {} }) {
    const stageDirectory = join(root, "demos", stage);
    const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
    if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler with npm test first.");
    const output = join(root, "artifacts", stage);
    mkdirSync(output, { recursive: true });
    const evidence = mkdtempSync(join(output, "run-"));

    run("dotnet", ["build", "-c", "Release", join(stageDirectory, fixture)]);
    const dll = join(stageDirectory, fixture, "bin", "Release", framework, assemblyFile);
    const oracleProject = join(root, oracleOption?.project ?? "demos/stage-380-gdi-device-contexts/Oracle");
    const oracleDll = join(root, oracleOption?.dll ?? "demos/stage-380-gdi-device-contexts/Oracle/bin/Release/net10.0/GdiOracle.dll");
    runOn32BitClr(wasm32Runtime(), oracleProject, oracleDll, [evidence, dll]);
    const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
    assert.equal(oracle.process, "X86");
    const files = [compilerPath, ...oracle.files].map(path => readFileSync(path));
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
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
        "/host/gdiplus-host.mjs": join(hostDirectory, "gdiplus-host.mjs"),
        "/host/guest-callbacks.mjs": join(hostDirectory, "guest-callbacks.mjs"),
        "/host/gdiplus-raster.mjs": join(hostDirectory, "gdiplus-raster.mjs"),
        "/host/gdiplus-images.mjs": join(hostDirectory, "gdiplus-images.mjs"),
        "/host/gdiplus-halftone.mjs": join(hostDirectory, "gdiplus-halftone.mjs"),
        "/host/gdi-palettes.mjs": join(hostDirectory, "gdi-palettes.mjs"),
        "/host/icon-host.mjs": join(hostDirectory, "icon-host.mjs"),
        "/host/system-icons.json": join(hostDirectory, "system-icons.json"),
        "/host/window-cursor.mjs": join(hostDirectory, "window-cursor.mjs"),
        // icon-host reads module resources with the Stage 73 PE reader.
        "/stage-73-executable-intake/loader/pe.mjs": join(root, "demos", "stage-73-executable-intake", "loader", "pe.mjs")
    };
    for (const file of [...extensions.map(extension => extension.file), ...registries.map(registry => registry.file), ...assets])
        modules["/host/" + file] = join(hostDirectory, file);
    for (const name of [...Object.keys(browserExpected), ...Object.keys(tolerances), ...Object.keys(expectedStops)])
        assert.ok(oracle.cases.some(test => test.name === name), "the stage names an unknown kernel " + name);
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
        const results = await page.evaluate(async ({ cases, count, tolerant, extensionModules, registryModules, assemblyFile }) => {
            const native = await import("/native-imports.mjs");
            const { createGdiHost } = await import("/host/gdi-host.mjs");
            const { createGdiplusHost } = await import("/host/gdiplus-host.mjs");
            const { createGuestCallbacks } = await import("/host/guest-callbacks.mjs");
            const { createGdiPalettes } = await import("/host/gdi-palettes.mjs");
            const { createIconHost } = await import("/host/icon-host.mjs");
            // Lane C3's system cursors (decision 0126); the window state only keys its cursor state.
            const { createCursorRegistry } = await import("/host/window-cursor.mjs");
            const extensions = await Promise.all(extensionModules.map(async ({ file, export: name }) => (await import("/host/" + file))[name]));
            const registryFactories = await Promise.all(registryModules.map(async ({ file, export: name }) => (await import("/host/" + file))[name]));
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
                const gdi = createGdiHost({ extensions: [createGdiPalettes] });
                // The fixture as a loaded module (#417): on Windows the CLR maps the fixture DLL
                // through the loader, so GetModuleHandleW(<assembly file>) finds it and LoadIconW
                // reads its Win32 resources. In a launch, win32-host answers GetModuleHandleW and
                // moduleImage; this stands in for it with that one module.
                const fixtureModule = 0x10000000;
                const modules = {
                    "kernel32!GetModuleHandleW"(state, name) {
                        const view = new DataView(state.memory.buffer);
                        let text = "";
                        for (let at = name >>> 0; at && view.getUint16(at, true); at += 2) text += String.fromCharCode(view.getUint16(at, true));
                        if ((name >>> 0) !== 0 && text.toLowerCase() === assemblyFile.toLowerCase()) return fixtureModule;
                        throw Error("StandardWasm stage harness: GetModuleHandleW(" + ((name >>> 0) ? JSON.stringify(text) : "NULL") + ") is not the fixture module");
                    }
                };
                const icons = createIconHost({ gdi, moduleImage: handle => handle === fixtureModule ? parts[0] : undefined });
                const callbacks = createGuestCallbacks();
                const gdiplus = createGdiplusHost({ gdi, extensions, iconImage: icons.iconImage, callbacks });
                const memory = new WebAssembly.Memory({ initial: 1 });
                const state = { system: 0, pinvoke: 0, memory };
                const others = Object.assign({}, ...registryFactories.map(create => create().registry));
                const imports = native.nativeImports(module, { ...native.windowsScalars, ...modules, ...others, ...createCursorRegistry({}), ...gdi.registry, ...icons.registry,
                    ...gdiplus.registry }, state);
                if (WebAssembly.Module.imports(module).some(entry => entry.module === "standardwasm:resources" && entry.name === "memory"))
                    imports["standardwasm:resources"] = { memory };
                const instance = await WebAssembly.instantiate(module, imports);
                callbacks.bind(instance.exports, token => {
                    throw Error("StandardWasm stage harness: no host object behind native pointer 0x" + (token >>> 0).toString(16));
                });
                let value;
                try { value = String(instance.exports.run()); } catch (error) { value = "threw " + error; }
                const pixels = gdi.debug.lastDIBits;
                results.push({ name: test.name, value, imports: native.nativeEntries(module).map(entry => entry.key),
                    pixels: (value === test.expected && !tolerant.includes(test.name)) || !pixels ? undefined : { width: pixels.width, height: pixels.height, pixels: Array.from(pixels.pixels) } });
            }
            return results;
        }, { cases, count: files.length, tolerant: Object.keys(tolerances), extensionModules: extensions, registryModules: registries, assemblyFile });

        const failures = [];
        for (const [index, result] of results.entries()) {
            const test = cases[index];
            const tolerance = tolerances[test.name];
            if (result.value === test.expected && tolerance) {
                const windows = JSON.parse(readFileSync(join(evidence, test.name + ".pixels.json"), "utf8"));
                const browserPixels = result.pixels?.pixels ?? [];
                let differing = 0, worst = 0, outliers = 0;
                windows.pixels.forEach((pixel, i) => {
                    const a = pixel >>> 0, b = browserPixels[i] >>> 0;
                    if (a === b) return;
                    differing++;
                    let delta = 0;
                    for (const shift of [0, 8, 16, 24]) delta = Math.max(delta, Math.abs((a >>> shift & 0xff) - (b >>> shift & 0xff)));
                    if (delta > tolerance.delta) outliers++;
                    else worst = Math.max(worst, delta);
                });
                result.tolerance = { differing, worst, outliers, allowed: tolerance };
                writeFileSync(join(evidence, test.name + ".browser.json"), JSON.stringify(result.pixels));
                if (browserPixels.length === windows.pixels.length && outliers <= tolerance.outliers) continue;
                failures.push(test.name + ": " + differing + " pixels differ, " + outliers + " by more than " + tolerance.delta +
                    " (allowed " + tolerance.outliers + ")");
                continue;
            }
            const stop = expectedStops[test.name];
            if (stop) {
                const [assembly, methodDef, il] = result.diagnostic ?? [];
                const reached = result.compileStatus === -2 && basename(oracle.files[assembly] ?? "") === stop.assembly &&
                    methodDef === stop.methodDef && il === stop.il;
                if (reached) { result.expectedStop = stop; continue; }
                failures.push(test.name + ": expected the located -2 at " + stop.assembly + " MethodDef " + stop.methodDef + " IL " + stop.il +
                    ", got " + (result.compileStatus !== undefined ? "compile status " + result.compileStatus + " at " + result.diagnostic
                        : "a module returning " + result.value + " (CLR " + test.expected + "); update the expected stop"));
                continue;
            }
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
        for (const result of results.filter(r => r.tolerance))
            console.log("  " + result.name + ": " + result.tolerance.differing + " pixels differ; " + result.tolerance.outliers +
                " by more than " + result.tolerance.allowed.delta + " (allowed " + result.tolerance.allowed.outliers + ").");
        for (const result of results.filter(r => r.expectedStop))
            console.log("  " + result.name + ": stops as recorded at " + result.expectedStop.assembly + " MethodDef " +
                result.expectedStop.methodDef + " IL " + result.expectedStop.il + (result.expectedStop.reason ? " (" + result.expectedStop.reason + ")" : "") + ".");
        const stopped = results.filter(r => r.expectedStop).length;
        console.log("Edge " + browser.version() + " matched " + (cases.length - stopped) + " kernels with the x86 CLR " + oracle.runtime +
            " on Windows " + oracle.windows + ": " + summary + "." + (stopped ? " " + stopped + " stop at their recorded sites." : ""));
        return { results, evidence };
    } finally { await browser.close(); }
}
