// In-browser compile speed (#329): times one trapping bundle build (decision 0180) of a mid-size input,
// Stage 599's calendar entry (TaiwanCalendar's reach into CoreLib), natively and in headless Edge.
//   node scripts/bench-compile.mjs [--compiler=artifacts/BootstrapLibrary.wasm] [--native-runs=2] [--edge-runs=1]
//                                  [--profile=artifacts/bench-compile/edge.cpuprofile] [--skip-native]
// Native: tools/CompileTiming runs Stage 13's BootstrapLibrary on the .NET JIT. Edge: the self-hosted
// compiler (the same library compiled to Wasm) in a headless Edge page, which the script always closes.
// Both builds must produce byte-identical modules. --profile records a CDP CPU profile of the Edge
// compile and prints the functions with the most self time; build the compiler with
// STANDARDWASM_FUNCTION_NAMES=1 (tools/PortableCompiler.Driver) so they have Type::Method names.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "./runtime-packs.mjs";
import { root } from "./toolchain.mjs";

const option = (name, fallback) => process.argv.find(arg => arg.startsWith("--" + name + "="))?.split("=")[1] ?? fallback;
const compilerPath = resolve(root, option("compiler", "artifacts/BootstrapLibrary.wasm"));
const nativeRuns = Number(option("native-runs", "2")), edgeRuns = Number(option("edge-runs", "1"));
const profilePath = option("profile", null);
const work = join(root, "artifacts", "bench-compile");
mkdirSync(work, { recursive: true });

// Inputs: Stage 599's assembly and dependencies (its x86 CLR oracle names them) and its entry.
const oraclePath = join(work, "stage-599-oracle.json");
if (!existsSync(oraclePath)) {
    const stage = join(root, "demos/stage-599-type-identity-traps");
    runOn32BitClr(wasm32Runtime(), join(stage, "Oracle/Oracle.csproj"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
}
const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));
const images = [oracle.assembly, ...oracle.dependencies].map(path => readFileSync(path));
const bundle = Buffer.concat(images.flatMap(image => {
    const header = Buffer.alloc(4);
    header.writeUInt32LE(image.length);
    return [header, image];
}));
const entries = Buffer.alloc(11);
entries.writeUInt32LE(oracle.entries[0].row, 0);
entries.writeUInt32LE(3, 4);
entries.write("run", 8, "ascii");
const bundlePath = join(work, "bundle.bin"), entriesPath = join(work, "entries.bin");
writeFileSync(bundlePath, bundle);
writeFileSync(entriesPath, entries);
console.log(`input: ${oracle.entries[0].name} over ${images.length} assemblies, ${(bundle.length / 1048576).toFixed(1)} MB`);

let native = null;
if (!process.argv.includes("--skip-native")) {
    const tool = join(root, "tools/CompileTiming");
    const build = spawnSync("dotnet", ["build", "-c", "Release", "-v", "q", tool], { stdio: "inherit" });
    assert.equal(build.status, 0, "building tools/CompileTiming");
    const run = spawnSync("dotnet", [join(tool, "bin/Release/net10.0/CompileTiming.dll"), bundlePath, entriesPath, String(nativeRuns)], { encoding: "utf8" });
    assert.equal(run.status, 0, run.stderr);
    native = JSON.parse(run.stdout.trim().split(/\r?\n/).at(-1));
    console.log(`native: ${native.length} bytes, ${native.traps} traps, first ${native.firstMs} ms, best ${native.bestMs} ms`);
}

// The page code: instantiate the compiler, upload the inputs, compile, and read the module back.
async function compileInPage({ runs }) {
    const fetchBytes = async path => new Uint8Array(await (await fetch(path)).arrayBuffer());
    const [compilerBytes, bundle, entries] = await Promise.all(["/compiler.wasm", "/bundle.bin", "/entries.bin"].map(fetchBytes));
    const t0 = performance.now();
    const { instance: { exports: compiler } } = await WebAssembly.instantiate(compilerBytes);
    const instantiateMs = performance.now() - t0;
    const upload = bytes => {
        const array = compiler.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) compiler.SetByte(array, i, bytes[i]);
        return array;
    };
    const t1 = performance.now();
    const bundleArray = upload(bundle), entriesArray = upload(entries);
    const uploadMs = performance.now() - t1;
    const times = [];
    let length = 0, traps = 0, output = null;
    for (let run = 0; run < runs; run++) {
        output = compiler.CreateBytes(1 << 24);
        const location = compiler.CreateDiagnostic(), warnings = compiler.CreateTrapWarnings(8192), messages = compiler.CreateBytes(1 << 23);
        const t = performance.now();
        length = compiler.CompileBundleTrapping(bundleArray, entriesArray, output, location, warnings, messages);
        times.push(performance.now() - t);
        traps = compiler.ReadWarning(warnings, 0);
    }
    const bytes = length > 0 ? Array.from({ length }, (_, i) => compiler.ReadByte(output, i)) : [];
    return { instantiateMs, uploadMs, times, length, traps, bytes };
}

const browser = await chromium.launch({ channel: "msedge", headless: true });
let edge;
try {
    const page = await browser.newPage();
    const assets = new Map([["/compiler.wasm", readFileSync(compilerPath)], ["/bundle.bin", bundle], ["/entries.bin", entries],
        ["/", Buffer.from("<!doctype html><title>bench</title>")]]);
    await page.route("http://bench.local/**", route => {
        const body = assets.get(new URL(route.request().url()).pathname);
        return body ? route.fulfill({ body, contentType: route.request().url().endsWith("/") ? "text/html" : "application/octet-stream" })
            : route.fulfill({ status: 404 });
    });
    await page.goto("http://bench.local/");
    const cdp = profilePath ? await page.context().newCDPSession(page) : null;
    if (cdp) {
        await cdp.send("Profiler.enable");
        await cdp.send("Profiler.setSamplingInterval", { interval: 500 });
        await cdp.send("Profiler.start");
    }
    edge = await page.evaluate(compileInPage, { runs: edgeRuns });
    if (cdp) {
        const { profile } = await cdp.send("Profiler.stop");
        writeFileSync(resolve(root, profilePath), JSON.stringify(profile));
        summarize(profile);
    }
    edge.version = browser.version();
} finally {
    await browser.close();
}
const best = Math.min(...edge.times);
console.log(`edge ${edge.version}: instantiate ${Math.round(edge.instantiateMs)} ms, upload ${Math.round(edge.uploadMs)} ms, ` +
    `compile ${edge.times.map(Math.round).join(", ")} ms (${edge.length} bytes, ${edge.traps} traps)`);
if (native) {
    const nativeBytes = readFileSync(join(work, "bundle.native.wasm"));
    assert.equal(edge.length, native.length, "Edge and native module lengths differ");
    assert.ok(Buffer.from(edge.bytes).equals(nativeBytes), "Edge and native modules differ");
    console.log(`Edge/native: ${(best / native.bestMs).toFixed(1)}x (best ${Math.round(best)} ms vs ${native.bestMs} ms); modules identical`);
}
writeFileSync(join(work, "results.json"), JSON.stringify({ compiler: compilerPath, native, edge: { ...edge, bytes: undefined } }, null, 1) + "\n");

// Self time per function (sample counts times the interval), the 40 largest.
function summarize(profile) {
    const self = new Map();
    const interval = (profile.endTime - profile.startTime) / Math.max(1, profile.samples.length) / 1000;
    for (const node of profile.nodes) {
        const name = node.callFrame.functionName || "(anonymous " + node.callFrame.url + ")";
        self.set(name, (self.get(name) ?? 0) + (node.hitCount ?? 0) * interval);
    }
    const total = [...self.values()].reduce((sum, value) => sum + value, 0);
    console.log(`profile: ${Math.round(total)} ms sampled; top self time:`);
    for (const [name, ms] of [...self].sort((a, b) => b[1] - a[1]).slice(0, 40))
        console.log(`  ${(100 * ms / total).toFixed(1).padStart(5)}%  ${Math.round(ms).toString().padStart(7)} ms  ${name}`);
}
