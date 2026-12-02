import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join, normalize } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Lane E platform-service stages (390 onward, decisions 0113 and 0114). The x86 CLR runs an
// ordinary .NET Standard fixture against the real Windows DLLs; its results are the oracle. Edge
// compiles the same DLL with the self-hosted compiler, one case method at a time, and runs it
// against the launch registries from platform-services.mjs, imported from the repository as the
// Stage 74 launch server serves them. Every value must match the CLR's.
// framework: the fixture's target framework (netstandard2.0 unless a fixture needs span APIs, such as Stage 466).
export function prepareOracle(stage, fixtureProject, fixtureName, evidenceName, framework = "netstandard2.0") {
    const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
    if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler first (npm test).");
    const output = join(root, "artifacts", evidenceName);
    mkdirSync(output, { recursive: true });
    const evidence = mkdtempSync(join(output, "run-"));
    run("dotnet", ["build", "-c", "Release", join(stage, fixtureProject)]);
    const fixture = join(stage, fixtureProject, "bin", "Release", framework, fixtureName + ".dll");
    runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
        [evidence, fixture]);
    const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
    assert.equal(oracle.process, "X86");
    return { compilerPath, evidence, oracle };
}

// Runs in the page. Each case compiles its method as the export "run" and gets a fresh launch:
// its own memory, window state (process and thread IDs) and registries.
async function runCases(compiler, images, cases, modules, platform = {}) {
    const { nativeEntries, nativeImports, windowsScalars } = modules.native;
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
        // A compiler status is reported as the case's value, so every case is seen in one run;
        // it can never equal a CLR result.
        if (status < 1 || status > capacity) {
            results.push({ name: test.name, value: "compiler status " + status + " at [" +
                [0, 1, 2].map(i => build.ReadDiagnostic(location, i)) + "]", expected: test.expected, imports: [] });
            continue;
        }
        const code = Uint8Array.from({ length: status }, (_, i) => build.ReadByte(output, i));
        const module = await WebAssembly.compile(code);
        // platform.production: instantiate through the Stage 74 launch host (resource-host.mjs), so
        // the dedicated standardwasm:win32 bindings and the typed registries run together (Stage 394).
        if (platform.production) {
            const { exports } = await modules.resource.instantiateManagedModule(module, build, [], {}, "Fixture.exe", undefined,
                undefined, { win32FileSystem: platform.filesystem, apartment: test.apartment ?? "sta" });
            results.push({ name: test.name, value: String(exports.run()), expected: test.expected,
                imports: nativeEntries(module).map(entry => entry.key) });
            continue;
        }
        const memory = new WebAssembly.Memory({ initial: 1 });
        const state = { system: 0, pinvoke: 0, memory };
        const { createPlatformServices, createWindowState } = modules.services;
        const registry = { ...windowsScalars,
            ...createPlatformServices({ ...platform, windows: createWindowState(), apartment: test.apartment ?? "sta" }) };
        const imports = nativeImports(module, registry, state);
        if (WebAssembly.Module.imports(module).some(entry => entry.module === "standardwasm:resources" && entry.name === "memory"))
            imports["standardwasm:resources"] = { memory };
        const instance = await WebAssembly.instantiate(module, imports);
        const value = String(instance.exports.run());
        results.push({ name: test.name, value, expected: test.expected, imports: nativeEntries(module).map(entry => entry.key) });
    }
    return results;
}

// Compiles and runs every oracle case in Edge, asserts it matches, and writes results.json.
// dlls: the DLL prefixes each case may import from. platform: createPlatformServices options for
// every case, such as a Win32 filesystem (Stage 393). platform.icu = { sidecar, data }: paths of the ICU
// sidecar Wasm and its icudt.dat; the page builds one sidecar (icu-sidecar.mjs) that every case's launch
// registry uses (Stage 413, decision 0123).
export async function verifyInEdge({ compilerPath, evidence, oracle }, dlls, summary, platform = {}) {
    const files = [compilerPath, ...oracle.files].map(path => readFileSync(path));
    const icuFiles = platform.icu ? { sidecar: readFileSync(platform.icu.sidecar), data: readFileSync(platform.icu.data) } : undefined;
    const pagePlatform = { ...platform, icu: Boolean(platform.icu), differences: undefined };
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    const browser = await chromium.launch({ channel: "msedge" });
    try {
        // platform.timeZone (an IANA id, Stage 491) also pins the page's own time zone, as a browser in that zone runs.
        const page = await browser.newPage(platform.timeZone ? { timezoneId: platform.timeZone } : {});
        await page.route("http://127.0.0.1/**", route => {
            const path = new URL(route.request().url()).pathname;
            if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
            if (icuFiles && path === "/icu-sidecar.wasm") return route.fulfill({ contentType: "application/wasm", body: icuFiles.sidecar });
            if (icuFiles && path === "/icudt.dat") return route.fulfill({ contentType: "application/octet-stream", body: icuFiles.data });
            if (path.startsWith("/repo/")) {
                const file = normalize(join(root, path.slice("/repo/".length)));
                if (!file.startsWith(normalize(root)) || !/\.(mjs|json)$/u.test(file)) return route.fulfill({ status: 404 });
                return route.fulfill({ contentType: file.endsWith(".json") ? "application/json" : "text/javascript", body: readFileSync(file) });
            }
            return route.fulfill({ contentType: "application/octet-stream", body: files[Number(path.slice(1))] });
        });
        await page.goto("http://127.0.0.1/");
        const edge = await page.evaluate(async ({ cases, count, source, platform }) => {
            const modules = {
                native: await import("/repo/scripts/native-imports.mjs"),
                services: await import("/repo/demos/stage-74-executable-entry/platform-services.mjs"),
                resource: platform.production ? await import("/repo/demos/stage-74-executable-entry/resource-host.mjs") : undefined,
            };
            const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
            if (platform.icu) {
                const { createIcuSidecar } = await import("/repo/demos/stage-74-executable-entry/icu-sidecar.mjs");
                const sidecar = await WebAssembly.compile(await (await fetch("/icu-sidecar.wasm")).arrayBuffer());
                const data = new Uint8Array(await (await fetch("/icudt.dat")).arrayBuffer());
                platform = { ...platform, icu: createIcuSidecar(sidecar, data) };
            }
            return (0, eval)("(" + source + ")")(bytes[0], bytes.slice(1), cases, modules, platform);
        }, { cases: oracle.cases, count: files.length, source: runCases.toString(), platform: pagePlatform });
        // platform.differences: { case: { edge, issue, reason } }, located profile differences (Stage 413). Such a
        // case must return exactly the recorded browser value and must still differ from Windows, so a fixed
        // difference fails until its entry is removed. Every other case must match Windows exactly.
        const differences = platform.differences ?? {};
        for (const result of edge) {
            const known = differences[result.name];
            const status = known ? (result.value === known.edge && result.value !== result.expected ? "diff" : "FAIL") :
                result.value === result.expected ? "ok  " : "FAIL";
            console.log(`  ${status} ${result.name}: Edge ${result.value}, CLR ${result.expected}` +
                (known ? ` (known profile difference, #${known.issue}: ${known.reason})` : ""));
        }
        const mismatches = edge.filter(result => differences[result.name] ? result.value !== differences[result.name].edge ||
            result.value === result.expected : result.value !== result.expected);
        assert.equal(mismatches.length, 0, mismatches.map(result => result.name).join(", ") + " differ from the x86 CLR or their recorded difference");
        for (const name of Object.keys(differences)) assert.ok(edge.some(result => result.name === name), "no case " + name);
        // Every case reached the host through typed native imports of the expected DLLs only.
        // A stage that lowers to runtime imports rather than DLL entries (Stage 417, Monitor) passes no DLLs
        // and must then import no native entry at all.
        const allowed = new RegExp("^(" + [...dlls, "standardwasm:native"].join("|") + ")!");
        for (const result of edge)
            assert.ok(dlls.length ? result.imports.length && result.imports.every(key => allowed.test(key)) : result.imports.length === 0,
                result.name + " imports " + result.imports.join(", "));
        writeFileSync(join(evidence, "results.json"), JSON.stringify({
            compiler: { path: compilerPath, sha256: sha256(files[0]) }, fixture: sha256(files[1]),
            runtime: oracle.runtime, os: oracle.os, clrProcess: oracle.process, edge: browser.version(), results: edge
        }, null, 2) + "\n");
        console.log("Compiler SHA-256 " + sha256(files[0]) + ".");
        const known = Object.keys(differences).length;
        console.log("Edge " + browser.version() + " matched " + (edge.length - known) + " " + summary + " from the x86 CLR " +
            oracle.runtime + " on " + oracle.os + (known ? "; " + known + " recorded profile differences" : "") + ".");
    } finally { await browser.close(); }
}
