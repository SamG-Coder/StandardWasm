// Decision 0180: run the WinForms reference app (Stage 72) as a trapping build in hidden Edge.
//
//   npm run winforms:traps              build, run startup headless, write the report and exit
//   npm run winforms:traps -- --serve   also keep the launcher page open for an interactive run
//   npm run winforms:traps -- --no-icu  run without the ICU sidecar (otherwise a missing sidecar stops the run)
//
// The native compiler builds the original framework-dependent publish with CompileBundleTrapping
// (Stage 117's Census --trap-entry): every method it cannot compile (a located -2) becomes a run-time
// trap instead of failing the build. Compiling WinForms inside the page took over an hour, so the
// launcher page runs that prebuilt module (?prebuilt) in hidden Edge (no desktop window) until the
// app finishes or a trap fires. A build stop is reported without opening Edge. The report names every trap, the trap that fired
// (the module's "\0trapMethod" export), or the build's stop when a -1 or another status remains.
// Results: artifacts/winforms-traps/report.json and report.html.
//
// #232 (lane C3b), the milestone's done condition: the run ends at the message loop's first idle with a window shown
// (state "ran", ?idle), as Application.Run reaches it after the form's creation and first paint. The form's client
// area is then compared, pixel for pixel at tolerance 0 (alpha byte included, as Stages 631 and 852 do), with the
// recorded Windows frame of the same app (--reference <recording.json>; for Stage 72's app, Stage 631's
// recorded/reference-frame.win-x86.json), and frame-diff.png shows the recording, Edge's frame and the difference.
import { readdirSync, readFileSync, mkdirSync, writeFileSync, existsSync, statSync } from "node:fs";
import { basename, dirname, join, relative, resolve } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "./toolchain.mjs";
import { wasm32Runtime, win32DesktopRuntime } from "./runtime-packs.mjs";
import { serveLaunch } from "../demos/stage-74-executable-entry/launch-server.mjs";
import { compareFrames, decodeFrame, expandRuns, writeDiffPng, writeFramePng } from "./frame-diff.mjs";

const serve = process.argv.includes("--serve");
// --app <project>: run another executable through the same native build and ?prebuilt Edge path (a smaller
// trapping build exercises that path before the WinForms module builds). The default is Stage 72's app.
const appIndex = process.argv.indexOf("--app");
const appProject = appIndex > 0 ? resolve(process.argv[appIndex + 1]) :
    join(root, "demos/stage-72-winforms-windows-reference/App/WinFormsReference.csproj");
const appName = basename(appProject, ".csproj");
// --timeout <seconds>: how long the Edge run may take before the script reports it and closes Edge (default 65 min).
const timeoutIndex = process.argv.indexOf("--timeout");
const runTimeout = (timeoutIndex > 0 ? Number(process.argv[timeoutIndex + 1]) : 65 * 60) * 1000;
const output = join(root, "artifacts", appIndex > 0 ? "traps-" + appName : "winforms-traps");
const publish = join(output, "publish");
mkdirSync(output, { recursive: true });
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compilerPath)) throw Error("Build the self-hosted compiler with npm test first, or set STANDARDWASM_COMPILER_PATH.");

run("dotnet", ["publish", appProject, "-c", "Release",
    "--no-self-contained", "-o", publish]);
const files = [];
(function collect(directory) {
    for (const name of readdirSync(directory)) {
        const path = join(directory, name);
        if (statSync(path).isDirectory()) collect(path);
        else files.push({ name: relative(publish, path).replaceAll("\\", "/"), path });
    }
})(publish);

// The framework DLLs the census found reachable from Program.Main (Stage 117), or Stage 148's
// startup set when no census has run.
const runtime = wasm32Runtime();
// Decision 0123: CoreLib's culture paths load ICU (GlobalizationNative_LoadICU). Without platform.icu that
// fails, so GlobalizationMode's type initializer throws and every culture-dependent path dies. Serve lane
// B's sidecar (Stage 336's build-icu.ps1) and the browser-wasm icudt.dat, located as Stage 413 does.
// A run without them reports misleading culture traps, so it stops here, before the native build, unless
// --no-icu asks for exactly that.
const icuSidecar = process.env.STANDARDWASM_ICU_SIDECAR || join(root, "artifacts", "icu-sidecar.wasm");
const icuData = process.env.STANDARDWASM_ICU_DATA || join(process.env.USERPROFILE ?? "", ".nuget", "packages",
    "microsoft.netcore.app.runtime.mono.browser-wasm", runtime.version, "runtimes", "browser-wasm", "native", "icudt.dat");
const icu = existsSync(icuSidecar) && existsSync(icuData);
if (!icu && !process.argv.includes("--no-icu")) {
    console.error("winforms:traps needs ICU (decision 0123), and " +
        (existsSync(icuSidecar) ? "the ICU data " + icuData : "the ICU sidecar " + icuSidecar) + " is missing. Either:\n" +
        "  - build the sidecar with Stage 336's build-icu.ps1 (it writes artifacts/icu-sidecar.wasm);\n" +
        "  - copy artifacts/icu-sidecar.wasm from a worktree that built it;\n" +
        "  - or set STANDARDWASM_ICU_SIDECAR (and STANDARDWASM_ICU_DATA, if the browser-wasm runtime pack is not\n" +
        "    restored) to existing files.\n" +
        "Pass --no-icu to run without ICU anyway; culture-dependent code then fails at its ICU load.");
    process.exit(2);
}
if (!icu) console.log("No ICU (--no-icu): culture-dependent code will fail at its ICU load.");
const desktop = win32DesktopRuntime(runtime.version);
const censusPath = join(root, "artifacts", "winforms-census", "census.json");
const stage148 = ["System.Windows.Forms", "System.Windows.Forms.Primitives", "System.Private.Windows.Core", "System.Drawing.Common",
    "System.Private.Windows.GdiPlus", "System.Private.CoreLib", "System.Runtime", "System.ComponentModel.Primitives", "System.Collections",
    "System.Threading", "System.Drawing.Primitives", "System.ComponentModel", "System.ComponentModel.TypeConverter",
    "System.Collections.Concurrent", "System.Collections.Specialized", "System.ObjectModel", "System.Threading.Thread"];
const names = existsSync(censusPath)
    ? JSON.parse(readFileSync(censusPath, "utf8")).inputs.map(input => input.file.replace(/\.dll$/u, ""))
    : stage148;
const framework = [...new Set(names)].flatMap(name => {
    for (const directory of [desktop.desktop, desktop.shared]) {
        const path = join(directory, name + ".dll");
        if (existsSync(path)) return [{ name: name + ".dll", path }];
    }
    return [];
});

// Native trapping build (Census --trap-entry): the module and its trap list, in the compiler's trap order.
// --module <path.wasm>: run an existing natively built module (its traps.json beside it) instead of
// building one, for example another lane's WinForms module.
const moduleIndex = process.argv.indexOf("--module");
const native = moduleIndex > 0 ? dirname(resolve(process.argv[moduleIndex + 1])) : join(output, "native");
if (moduleIndex < 0) {
    run("dotnet", ["build", join(root, "demos/stage-117-winforms-census/Census"), "-c", "Release"]);
    run("dotnet", [join(root, "demos/stage-117-winforms-census/Census/bin/Release/net10.0/Census.dll"),
        join(publish, appName + ".dll"), desktop.desktop, desktop.shared, join(output, "census"), "--trap-entry", native,
        // --names: a Wasm name section, so a stack trace in the report names the generated functions.
        ...(process.argv.includes("--names") ? ["--function-names"] : []),
        // --instruction-traps <startup-traps.json> (decision 0221 amendment): the startup trace's executed trapped methods
        // take instruction traps, so they run their common paths; every other method keeps the whole-method trap.
        ...(process.argv.includes("--instruction-traps")
            ? ["--instruction-traps", resolve(process.argv[process.argv.indexOf("--instruction-traps") + 1])] : []),
        // --collect-stops (discovery only, decision 0180 amendment): every failure but -3, -1 included,
        // becomes a located trap, so a complete module runs before every build stop is fixed.
        ...(process.argv.includes("--collect-stops") ? ["--collect-stops"] : [])]);
}
const nativeReport = JSON.parse(readFileSync(join(native, "traps.json"), "utf8"));
const nativeTraps = nativeReport.traps.map((trap, index) => ({ ordinal: index + 1, method: trap.method, site: trap.site,
    offset: trap.offset, kind: trap.kind, message: trap.message }));
// Decision 0221: traps by kind. "compiler -1" and "unresolved -6" are compiler gaps on valid IL, tracked on #232.
const trapKinds = {};
for (const trap of nativeTraps) trapKinds[trap.kind ?? "method"] = (trapKinds[trap.kind ?? "method"] ?? 0) + 1;
console.log("Native trapping build: " + nativeTraps.length + " traps (" +
    Object.entries(trapKinds).map(([kind, count]) => count + " " + kind).join(", ") + ").");
const modulePath = moduleIndex > 0 ? resolve(process.argv[moduleIndex + 1]) : join(native, "WinFormsReference.wasm");
if (moduleIndex < 0 && nativeReport.status <= 0 || !existsSync(modulePath)) {
    const report = { native: true, seconds: Math.round(nativeReport.milliseconds / 1000), framework: framework.map(file => file.name),
        state: "unsupported", result: { state: "unsupported", compilerStatus: nativeReport.status, stop: nativeReport.stop, traps: nativeTraps } };
    writeFileSync(join(output, "report.json"), JSON.stringify(report, null, 2) + "\n");
    writeFileSync(join(output, "report.html"), html(report));
    console.log(`WinForms reference app, native trapping build (${report.seconds} s): stops at status ${nativeReport.status}, ` +
        `${nativeReport.stop?.site} (${nativeReport.stop?.category}), after ${nativeTraps.length} trapped methods.`);
    console.log("Report: " + join(output, "report.html"));
    process.exit(0);
}

// A module that does not validate cannot load in any engine, and Edge only reports a closed page. Report the engine's
// own error (the failing function and offset) without opening Edge.
const moduleBytes = readFileSync(modulePath);
if (!WebAssembly.validate(moduleBytes)) {
    let error = "invalid module";
    try { new WebAssembly.Module(moduleBytes); } catch (failure) { error = String(failure.message ?? failure); }
    const report = { native: true, seconds: Math.round(nativeReport.milliseconds / 1000), framework: framework.map(file => file.name),
        state: "invalid", moduleBytes: moduleBytes.length,
        result: { state: "invalid", compilerStatus: nativeReport.status, error, traps: nativeTraps } };
    writeFileSync(join(output, "report.json"), JSON.stringify(report, null, 2) + "\n");
    writeFileSync(join(output, "report.html"), html(report));
    console.log(`WinForms reference app, native trapping build (${report.seconds} s): a ${moduleBytes.length}-byte module with ` +
        `${nativeTraps.length} trapped methods that does not validate: ${error}`);
    console.log("Report: " + join(output, "report.html"));
    process.exit(0);
}

// The natively built module and its traps, for the launcher's ?prebuilt run, served as files.
const trapsPath = join(output, "prebuilt-traps.json");
writeFileSync(trapsPath, JSON.stringify(nativeTraps));
const server = await serveLaunch(serve ? 5174 : 0, compilerPath, [
    ["/prebuilt/module.wasm", ["application/wasm", modulePath]], ["/prebuilt/traps.json", ["application/json", trapsPath]],
    // #232 (lane C3b): the bundle the module was compiled from, so the launch's embedded-resource lookups read the
    // images in the module's own owner order (Census bundle order, not the launch's asset order).
    ...(existsSync(join(native, "bundle.bin")) ? [["/prebuilt/bundle.bin", ["application/octet-stream", join(native, "bundle.bin")]]] : []),
    ...(icu ? [["/prebuilt/icu-sidecar.wasm", ["application/wasm", icuSidecar]], ["/prebuilt/icudt.dat", ["application/octet-stream", icuData]]] : [])]);
// --serve keeps the launch interactive, and --no-idle runs the entry as before (no "ran" stop); otherwise the run ends
// at the message loop's first idle (state "ran").
const url = server.url + "/?run&traps&prebuilt" + (serve || process.argv.includes("--no-idle") ? "" : "&idle");
// STANDARDWASM_EDGE_ARGS: extra browser arguments for diagnosis, for example "--js-flags=--stack-size=4000".
const edgeArgs = (process.env.STANDARDWASM_EDGE_ARGS ?? "").split(" ").filter(Boolean);
// --pause-on-exceptions (diagnosis): the launch worker's debugger pauses at every thrown exception and the
// report records each pause's top frames (Wasm function names with --names), so an exception that escapes
// the entry point can be traced to the code that threw it.
const pauseOnExceptions = process.argv.includes("--pause-on-exceptions");
const debugPort = 9300 + Math.floor(Math.random() * 500);
if (pauseOnExceptions) edgeArgs.push("--remote-debugging-port=" + debugPort);
const browser = await chromium.launch({ channel: "msedge", args: edgeArgs }); // headless: no desktop window

// A minimal DevTools-protocol client (flattened sessions): Playwright has no debugger for workers.
async function watchExceptions(port, limit) {
    const { webSocketDebuggerUrl } = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json();
    const socket = new WebSocket(webSocketDebuggerUrl);
    await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = reject; });
    let id = 0;
    const pending = new Map(), pauses = [];
    let count = 0;
    const send = (method, params = {}, sessionId) => new Promise(resolve => {
        pending.set(++id, resolve);
        socket.send(JSON.stringify({ id, method, params, ...(sessionId ? { sessionId } : {}) }));
    });
    socket.onmessage = async ({ data }) => {
        const message = JSON.parse(data);
        if (message.id) {
            pending.get(message.id)?.(message.result ?? message.error);
            pending.delete(message.id);
        } else if (message.method === "Target.attachedToTarget") {
            const { sessionId, targetInfo, waitingForDebugger } = message.params;
            if (targetInfo.type === "worker") {
                await send("Debugger.enable", {}, sessionId);
                await send("Debugger.setPauseOnExceptions", { state: "all" }, sessionId);
            }
            if (waitingForDebugger) send("Runtime.runIfWaitingForDebugger", {}, sessionId);
        } else if (message.method === "Debugger.paused") {
            count++;
            const frames = message.params.callFrames.slice(0, 24).map(frame => (frame.functionName || "?") + " @ " +
                frame.url.split("/").pop() + ":" + frame.location.lineNumber + ":" + frame.location.columnNumber);
            pauses.push({ ordinal: count, reason: message.params.reason, frames });
            if (pauses.length > limit) pauses.shift();
            send("Debugger.resume", {}, message.sessionId);
        }
    };
    const { targetInfos } = await send("Target.getTargets");
    const target = targetInfos.find(info => info.type === "page" && info.url.includes("prebuilt"));
    const { sessionId } = await send("Target.attachToTarget", { targetId: target.targetId, flatten: true });
    await send("Target.setAutoAttach", { autoAttach: true, waitForDebuggerOnStart: true, flatten: true }, sessionId);
    return { pauses, count: () => count, close: () => socket.close() };
}
let report;
try {
    const page = await browser.newPage();
    // A large module can take minutes in the page: forward its console and errors, and log the status
    // text every 30 s, so a hang shows where it stopped.
    page.on("console", message => console.log("[page] " + message.text().slice(0, 400)));
    page.on("pageerror", error => console.log("[page error] " + error.message));
    page.on("worker", worker => worker.on("close", () => console.log("[worker closed] " + worker.url())));
    const progress = setInterval(() => page.locator("#status").evaluate(element =>
        element.dataset.state + ": " + element.textContent.slice(0, 200)).then(text => console.log("[status] " + text), () => {}), 30000);
    await page.goto(url);
    await page.locator("#framework").setInputFiles(framework.map(file => file.path));
    await page.locator("#files").setInputFiles(files.filter(file => !file.name.includes("/")).map(file => file.path));
    await page.waitForFunction(() => document.querySelector("#status").dataset.state === "ready", null, { timeout: 120000 });
    const exceptions = pauseOnExceptions ? await watchExceptions(debugPort, 40) : null;
    const started = Date.now();
    await page.getByRole("button", { name: "Run managed entry" }).click();
    await page.waitForFunction(() => ["finished", "ran", "unsupported", "error", "trapped", "exception"].includes(
        document.querySelector("#status").dataset.state), null, { timeout: runTimeout });
    clearInterval(progress);
    const state = await page.locator("#status").evaluate(element => element.dataset.state);
    const text = await page.locator("#status").textContent();
    let result;
    try { result = JSON.parse(text); } catch { result = { state, message: text }; }
    report = { url, edge: browser.version(), compiler: compilerPath, native: true, nativeSeconds: Math.round(nativeReport.milliseconds / 1000),
        seconds: Math.round((Date.now() - started) / 1000),
        framework: framework.map(file => file.name), state, result };
    if (exceptions) {
        // The last 40 exception pauses, newest last: the escaping exception's throw site is among the last.
        report.exceptionPauses = { total: exceptions.count(), last: exceptions.pauses };
        exceptions.close();
        for (const pause of exceptions.pauses.slice(-4))
            console.log(`[exception #${pause.ordinal} ${pause.reason}]\n  ` + pause.frames.join("\n  "));
    }
} finally {
    // Never leave headless Edge running (#329, 2026-12-03); --serve keeps only the local server.
    await browser.close();
}
writeFileSync(join(output, "report.json"), JSON.stringify(report, null, 2) + "\n");
writeFileSync(join(output, "report.html"), html(report));

const { result } = report;
console.log(`WinForms reference app, trapping build in Edge ${report.edge} (${report.seconds} s): ${report.state}.`);
if (result.traps) console.log(`  ${result.traps.length} trapped methods.`);
if (result.trap) console.log(`  First trap hit: #${result.trap.ordinal} ${result.trap.message}`);
if (result.stack) console.log("  Trap stack:\n" + result.stack.split("\n").map(line => "    " + line).join("\n"));
if (result.state === "exception") console.log(`  Unhandled exception: ${result.type ?? "(type unknown)"} on tag ${result.tag}.`);
if (result.diagnostic) console.log(`  Build stop: status ${result.compilerStatus} at [${result.diagnostic.join(", ")}].`);
if (result.exitCode !== undefined) console.log(`  Exit code ${result.exitCode}.`);
if (result.state === "ran") reportFrame(result.frame);
console.log("Report: " + join(output, "report.html"));
if (serve) console.log("Launcher page (drop the publish folder and the framework DLLs, then Run): " + url);
else await server.close();

function html(report) {
    const escape = text => String(text).replace(/[&<>"]/gu, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);
    const { result } = report;
    const fired = result.trap?.ordinal;
    const rows = (result.traps ?? []).map(trap =>
        `<tr${trap.ordinal === fired ? ' class="fired"' : ""}><td>${trap.ordinal}</td><td>${escape(trap.message)}</td></tr>`).join("\n");
    const summary = result.trap ? `First trap hit: #${fired}, ${escape(result.trap.message)}` :
        result.error ? `The native build produced a module that does not validate: ${escape(result.error)}` :
        result.stop ? `The native build stops at status ${result.compilerStatus}, at ${escape(result.stop.site)} (${escape(result.stop.category ?? "")}).` :
        result.diagnostic ? `The build stops at status ${result.compilerStatus}, located at [${result.diagnostic.join(", ")}].` :
        result.exitCode !== undefined ? `Startup finished with exit code ${result.exitCode}.` : escape(result.message ?? report.state);
    return `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>WinForms trapping build</title>
<style>
:root { color-scheme: light dark; --fg: #1d1d1f; --bg: #fff; --muted: #6e6e73; --line: #d2d2d7; --hit: #fff4d6; }
@media (prefers-color-scheme: dark) { :root { --fg: #f5f5f7; --bg: #1c1c1e; --muted: #a1a1a6; --line: #3a3a3c; --hit: #4a3b12; } }
body { font: 15px/1.5 system-ui, sans-serif; color: var(--fg); background: var(--bg); margin: 0 auto; max-width: 72rem; padding: 1.5rem 16px; }
h1 { font-size: 1.4rem; margin: 0 0 .25rem; } p.meta { color: var(--muted); margin: 0 0 1.25rem; }
.state { font-size: 1.1rem; padding: .75rem 1rem; border: 1px solid var(--line); border-radius: 8px; margin-bottom: 1.25rem; }
table { border-collapse: collapse; width: 100%; } td, th { text-align: left; padding: .4rem .5rem; border-bottom: 1px solid var(--line); vertical-align: top; }
td:first-child { width: 3rem; color: var(--muted); } tr.fired td { background: var(--hit); font-weight: 600; }
</style></head><body>
<h1>WinForms reference app: trapping build</h1>
<p class="meta">Decision 0180. Edge ${escape(report.edge)}, hidden page, ${report.seconds} s. State: <b>${escape(report.state)}</b>.</p>
<div class="state">${summary}</div>
<h2>${(result.traps ?? []).length} trapped methods</h2>
<table><thead><tr><th>#</th><th>Trap message</th></tr></thead><tbody>
${rows}
</tbody></table>
</body></html>
`;
}

// #232 (lane C3b): the form at the message loop's first idle, compared with the recorded Windows frame.
function reportFrame(frame) {
    const referenceIndex = process.argv.indexOf("--reference");
    const referencePath = referenceIndex > 0 ? resolve(process.argv[referenceIndex + 1]) : appIndex > 0 ? null :
        join(root, "demos/stage-631-reference-form-frame/recorded/reference-frame.win-x86.json");
    console.log(`  Ran: the message loop went idle with window 0x${frame.hwnd.toString(16)} shown, client area ` +
        `${frame.width}x${frame.height}.`);
    const actual = decodeFrame(frame);
    if (!referencePath || !existsSync(referencePath)) {
        writeFramePng(join(output, "frame.png"), actual, frame.width, frame.height);
        console.log("  No recorded Windows frame for this app (pass --reference <recording.json>). Record one with Stage 631's\n" +
            "  capture.mjs pattern: the app on a private CreateDesktop desktop (never shown), its first-idle client area\n" +
            "  through GetDC/BitBlt. Edge's frame: " + join(output, "frame.png"));
        return;
    }
    const recording = JSON.parse(readFileSync(referencePath, "utf8"));
    if (recording.client.width !== frame.width || recording.client.height !== frame.height) {
        console.log(`  The recorded frame is ${recording.client.width}x${recording.client.height}; Edge's client area differs in size.`);
        return;
    }
    const expected = expandRuns(recording.client);
    const comparison = compareFrames(expected, actual, frame.width, frame.height);
    const png = join(output, "frame-diff.png");
    writeDiffPng(png, expected, actual, frame.width, frame.height);
    report.frameComparison = { reference: referencePath, ...comparison, png };
    writeFileSync(join(output, "report.json"), JSON.stringify(report, null, 2) + "\n");
    console.log(comparison.differing === 0
        ? `  Frame: all ${comparison.total} pixels match the recorded Windows frame (tolerance 0).`
        : `  Frame: ${comparison.differing} of ${comparison.total} pixels differ from the recorded Windows frame ` +
          `(tolerance 0), within [${comparison.bounds.join(", ")}]; first at (${comparison.first.x}, ${comparison.first.y}): ` +
          `Windows ${comparison.first.expected}, Edge ${comparison.first.actual}.`);
    console.log("  Recording | Edge | difference: " + png);
}
