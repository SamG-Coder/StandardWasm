import assert from "node:assert/strict";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 891 (#232): the System32 modules a desktop launch registers (desktop-kernel32.mjs, desktop-system-modules.mjs)
// as WinForms reaches them on the way to comctl32 (Control.CreateParams, Application.InitializeComCtlSupportsVisualStyles):
// kernel32 mapped before any load, a missing <StartupPath>\comctl32.dll, comctl32 and uxtheme from System32, and
// GetProcAddress of ImageList_WriteEx failing with ERROR_PROC_NOT_FOUND. A trapping build (decision 0180) runs
// Probe.All in Edge with the launch's own registration, which must return the x86 CLR's value without reaching a trap.
const stageName = "stage-891-desktop-system-modules";
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });
const oraclePath = join(evidence, "oracle.json");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle/Oracle.csproj"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));

const compilerBytes = readFileSync(process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm"));
const { instance: { exports: compiler } } = await WebAssembly.instantiate(compilerBytes);
const upload = bytes => {
    const array = compiler.CreateBytes(bytes.length);
    for (let i = 0; i < bytes.length; i++) compiler.SetByte(array, i, bytes[i]);
    return array;
};
const images = [oracle.assembly, ...oracle.dependencies].map(path => readFileSync(path));
const bundle = upload(Buffer.concat(images.flatMap(image => {
    const header = Buffer.alloc(4);
    header.writeUInt32LE(image.length);
    return [header, image];
})));
const entry = row => {
    const bytes = Buffer.alloc(11);
    bytes.writeUInt32LE(row, 0);
    bytes.writeUInt32LE(3, 4);
    bytes.write("run", 8, "ascii");
    return upload(bytes);
};
const capacity = 1 << 24;
const output = compiler.CreateBytes(capacity);
const location = compiler.CreateDiagnostic();
const diagnostic = () => [0, 1, 2].map(i => compiler.ReadDiagnostic(location, i));
const readModule = length => Uint8Array.from({ length }, (_, i) => compiler.ReadByte(output, i));
// CoreLib is the last dependency.
const started = Date.now();
const seconds = () => Math.round((Date.now() - started) / 1000) + " s";


// One trapping build of an entry; returns its module length and traps.
const warnings = compiler.CreateTrapWarnings(8192);
const messages = compiler.CreateBytes(1 << 23);
function trappingBuild(item) {
    const length = compiler.CompileBundleTrapping(bundle, entry(item.row), output, location, warnings, messages);
    if (length < 1 || length > capacity) throw Error(item.name + ": trapping build returned " + length + " at " + diagnostic());
    const count = compiler.ReadWarning(warnings, 0);
    assert.ok(count <= 8192, item.name + " recorded " + count + " traps; allocate at least that many warning records");
    const traps = [];
    let at = 0;
    for (let i = 0; i < count; i++) {
        const field = j => compiler.ReadWarning(warnings, 1 + 6 * i + j);
        const size = field(5);
        traps.push({ assembly: field(0), methodDef: field(1), site: [field(2), field(3), field(4)],
            message: String.fromCharCode(...Array.from({ length: size }, (_, k) => compiler.ReadByte(messages, at + k))) });
        at += size;
    }

    console.log(item.name + ": trapping build " + length + " bytes, " + traps.length + " trap(s), " + seconds());
    return { length, traps };
}

const all = oracle.all;
const { length, traps } = trappingBuild(all);
const count = traps.length;
// The trapping module holds most of CoreLib's reached code. It goes to the evidence directory and Edge
// fetches it, so the bytes never cross page.evaluate as a JS array (which exhausts Node's heap).
writeFileSync(join(evidence, "All.wasm"), readModule(length));

// The module may import host services, so Edge instantiates it through the stage-74 launcher host.
// It passes the services launch.mjs gives a desktop launch: the same two registration functions.
async function runInPage(instantiateManagedModule, registerDesktopKernel32, registerDesktopSystemModules) {
    const module = await WebAssembly.compile(await (await fetch("/module/All")).arrayBuffer());
    const desktop = { win32Desktop: true, configureNativeLibraries: registry => {
        registerDesktopKernel32(registry, "C:\\StandardWasm\\Temp\\");
        registerDesktopSystemModules(registry);
    } };
    const exports = (await instantiateManagedModule(module, {}, [], {}, undefined, undefined, undefined, desktop)).exports;
    let value;
    try { value = exports.run(); }
    catch (error) { value = error instanceof WebAssembly.Exception ? "managed exception" : "trap: " + error; }
    return { value, trap: exports["\0trapMethod"]?.value ?? null };
}

const server = await serveLaunch(0, new Uint8Array());
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    await page.route("**/module/All", route => route.fulfill({ contentType: "application/wasm",
        body: readFileSync(join(evidence, "All.wasm")) }));
    await page.goto(server.url);
    const edge = await page.evaluate(async source => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const { registerDesktopKernel32 } = await import("/launch/desktop-kernel32.mjs");
        const { registerDesktopSystemModules } = await import("/launch/desktop-system-modules.mjs");
        return (0, eval)("(" + source + ")")(instantiateManagedModule, registerDesktopKernel32, registerDesktopSystemModules);
    }, runInPage.toString());
    const results = { runtime: oracle.runtime, edge: browser.version(), cases: oracle.cases,
        all: { ...all, edge: edge.value, trapOrdinal: edge.trap, fired: edge.trap ? traps[edge.trap - 1] : null, traps } };
    writeFileSync(join(evidence, "results.json"), JSON.stringify(results, null, 2) + "\n");
    assert.ok(!edge.trap, "All reached trap " + edge.trap + ": " + JSON.stringify(results.all.fired));
    assert.equal(edge.value, all.expected, "All in Edge");
    console.log("Edge " + browser.version() + " matched the x86 CLR " + oracle.runtime + " on Probe.All (" + all.expected + ") of " + oracle.cases.length +
        " desktop System32 module cases (one trapping build with " + count + " trap(s), none reached)");
} finally {
    await browser.close();
    await server.close();
}
