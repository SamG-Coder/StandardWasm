// Stage 400 runner: Windows reference traces for the WinForms fixtures, the
// Edge replay of the same publishes through the Stage 74 launcher, and the
// generated results.md gate summary.
//
//   npm run demo -- stage-400-winforms-reference-traces [--no-rebuild] [--update-reference]
//       [--fixtures=Lifecycle,Button] [--windows-only]
//
// --no-rebuild reuses artifacts/StandardWasm.Compiler.wasm from the last npm test.
// --update-reference rewrites traces/<fixture>.windows-<dpi>dpi.jsonl from this run.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, writeFileSync } from "node:fs";
import { basename, join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { win32DesktopRuntime } from "../../scripts/runtime-packs.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";
import { replayInEdge } from "./edge-replay.mjs";
import { comparable, describeDivergence, firstDivergence, gateNames, parseTrace } from "./trace-compare.mjs";

if (process.platform !== "win32") throw Error("The Stage 400 Windows reference requires Windows.");
const stage = "demos/stage-400-winforms-reference-traces";
const stageRoot = join(root, stage);
const argument = name => process.argv.find(arg => arg.startsWith("--" + name + "="))?.split("=")[1];
const flag = name => process.argv.includes("--" + name);
const allFixtures = JSON.parse(readFileSync(join(stageRoot, "fixtures.json"), "utf8"));
const selected = argument("fixtures")?.split(",") ?? allFixtures.map(fixture => fixture.name);
const fixtures = allFixtures.filter(fixture => selected.includes(fixture.name));
assert.equal(fixtures.length, selected.length, "Unknown fixture in --fixtures");

const compiler = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!flag("windows-only") && !flag("no-rebuild")) run(process.execPath, ["scripts/test.mjs"]);

const base = join(root, "artifacts", "winforms-reference-traces");
mkdirSync(base, { recursive: true });
const evidence = mkdtempSync(join(base, "run-"));
console.log("Stage 400 evidence at " + evidence);

const environment = windowsEnvironment();
run("dotnet", ["build", stage + "/WindowsCapture", "-c", "Release"]);
const capture = join(stageRoot, "WindowsCapture/bin/Release/net10.0-windows/WindowsCapture.dll");

const results = [];
for (const fixture of fixtures) {
    const directory = join(evidence, fixture.name);
    const publish = join(directory, "publish");
    run("dotnet", ["publish", stage + "/Fixtures/" + fixture.name, "-c", "Release", "--no-self-contained", "-o", publish]);
    const exe = fixture.name + "Trace.exe";
    const windows = captureWindows(fixture, join(publish, exe), join(directory, "windows"), true);
    // The same app on the 32-bit CLR, whose pointer width matches wasm32. It must produce the same trace.
    const publishX86 = join(directory, "publish-x86");
    run("dotnet", ["publish", stage + "/Fixtures/" + fixture.name, "-c", "Release", "-r", "win-x86", "--no-self-contained", "-o", publishX86]);
    const windowsX86 = captureWindows(fixture, join(publishX86, exe), join(directory, "windows-x86"), false);
    results.push({ fixture: fixture.name, controls: fixture.controls, publish, exe, windows, windowsX86,
        hashes: Object.fromEntries(readdirSync(publish).sort().map(file => [file, sha256(join(publish, file))])) });
}

if (!flag("windows-only")) await replayAll();
writeFileSync(join(evidence, "results.json"), JSON.stringify({ environment, results }, null, 2) + "\n");
// A --windows-only or --fixtures run writes its summary into the evidence directory only, so the
// checked-in results.md always describes a complete run with the Edge replay.
const summary = flag("windows-only") || argument("fixtures") ? join(evidence, "results.md") : join(stageRoot, "results.md");
writeSummary(summary);
const windowsFailures = results.filter(result => !result.windows.matchesReference || !result.windowsX86.matchesReference);
if (windowsFailures.length)
    throw Error("Windows traces differ from the checked-in reference: " + windowsFailures.map(r => r.fixture).join(", "));
console.log(`Stage 400: ${results.length} fixtures matched their Windows reference traces as x64 and x86 apphosts at ${environment.dpi} DPI; ` +
    "summary written to " + summary);

function captureWindows(fixture, exe, output, writesReference) {
    const script = join(stageRoot, "Fixtures", fixture.name, "script.json");
    const process = spawnSync("dotnet", [capture, exe, script, output], { cwd: root, encoding: "utf8" });
    process.stdout && console.log(process.stdout.trim());
    const report = JSON.parse(readFileSync(join(output, "capture.json"), "utf8"));
    if (process.status !== 0 || report.failure) throw Error(fixture.name + " Windows capture failed: " + (report.failure ?? process.stderr));
    assert.equal(report.exitCode, 0, fixture.name + " exit code");
    const trace = parseTrace(readFileSync(join(output, "trace.jsonl"), "utf8"));
    const dpi = trace.find(event => event.event === "Load").dpi;
    assert.equal(dpi, environment.dpi, "The fixture and the capture saw different DPI");
    const referencePath = join(stageRoot, "traces", `${fixture.name}.windows-${dpi}dpi.jsonl`);
    // The checked-in reference holds only the compared fields, so it is stable across machines' runtime patch levels.
    const normalized = comparable(trace).map(event => JSON.stringify(event)).join("\n") + "\n";
    if (writesReference && (flag("update-reference") || !existsSync(referencePath))) {
        mkdirSync(join(stageRoot, "traces"), { recursive: true });
        writeFileSync(referencePath, normalized);
    }
    const divergence = firstDivergence(parseTrace(readFileSync(referencePath, "utf8")), trace);
    if (divergence) console.log(fixture.name + " Windows trace (" + basename(output) + "): " + describeDivergence(divergence));
    return { ...report, dpi, events: trace.length, paints: trace.filter(e => e.event === "Paint").length,
        font: trace.find(event => event.event === "Load").font, reference: referencePath.slice(root.length).replaceAll("\\", "/"),
        matchesReference: divergence === null, divergence };
}

async function replayAll() {
    if (!existsSync(compiler)) throw Error("Build the self-hosted compiler with npm test first.");
    const runtime = win32DesktopRuntime(process.env.STANDARDWASM_DESKTOP_VERSION || environment.desktopRuntime);
    const framework = desktopFrameworkAssets(runtime);
    const { url, close } = await serveLaunch(0, compiler);
    const edge = "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe";
    const browser = await chromium.launch({ executablePath: process.env.BROWSER_PATH || (existsSync(edge) ? edge : undefined) });
    environment.edge = browser.version();
    environment.compiler = { sha256: sha256(compiler), // The compiler source tree, which stays the same across commits that do not touch src/.
        sourceTree: spawnSync("git", ["rev-parse", "HEAD:src"], { cwd: root, encoding: "utf8" }).stdout.trim() };
    environment.suppliedFramework = { version: runtime.version, assets: framework.map(path => path.slice(path.lastIndexOf("\\") + 1)) };
    try {
        for (const result of results) {
            const script = JSON.parse(readFileSync(join(stageRoot, "Fixtures", result.fixture, "script.json"), "utf8"));
            const reference = parseTrace(readFileSync(join(root, result.windows.reference), "utf8"));
            result.edge = await replayInEdge({
                browser, launchUrl: url + "/?run", publish: result.publish, files: readdirSync(result.publish),
                framework, script, reference, dpi: environment.dpi, output: join(evidence, result.fixture, "edge")
            });
            result.edge.stopMethod = describeStop(result, framework);
            if (result.edge.stopMethod) result.edge.stop += " (" + result.edge.stopMethod + ")";
            console.log(result.fixture + " in Edge: " + gateNames.map(name => name + " " + result.edge.gates[name]).join(", ") +
                (result.edge.stop ? " — " + result.edge.stop : ""));
        }
    } finally {
        await browser.close();
        await close();
    }
}

// The compiler's diagnostic names an assembly by its bundle index: the entry assembly first,
// then the supplied framework files in the order the page received them (companions.mjs).
function describeStop(result, framework) {
    const diagnostic = result.edge.launcher.diagnostic;
    if (!diagnostic) return null;
    const assembly = diagnostic[0] === 0 ? join(result.publish, result.exe.replace(/\.exe$/i, ".dll")) : framework[diagnostic[0] - 1];
    if (!assembly) return null;
    if (diagnostic[1] <= 0) return basename(assembly);
    const described = spawnSync("dotnet", [capture, "--describe", assembly, String(diagnostic[1])], { encoding: "utf8" });
    if (described.status !== 0) return null;
    return basename(assembly) + " " + described.stdout.trim();
}

// The framework files Stage 74 supplies for the desktop publish (demos/stage-74-executable-entry/run.mjs):
// the Windows Desktop assemblies and the CoreLib facades the WinForms closure needs.
function desktopFrameworkAssets({ desktop, shared }) {
    return [
        ...["System.Windows.Forms.dll", "System.Windows.Forms.Primitives.dll", "System.Private.Windows.Core.dll",
            "System.Drawing.Common.dll", "System.Private.Windows.GdiPlus.dll"].map(path => join(desktop, path)),
        ...["System.Private.CoreLib.dll", "System.Runtime.dll", "System.ComponentModel.Primitives.dll",
            "Microsoft.Win32.Primitives.dll", "System.Collections.dll", "System.Threading.dll",
            "System.Drawing.Primitives.dll", "System.ComponentModel.dll", "System.ComponentModel.TypeConverter.dll",
            "System.Collections.Concurrent.dll", "System.Collections.Specialized.dll", "System.ObjectModel.dll",
            "System.Console.dll", "System.Runtime.InteropServices.dll"]
            .map(path => join(shared, path))
    ].filter(existsSync);
}

function windowsEnvironment() {
    const text = (command, args) => {
        const result = spawnSync(command, args, { encoding: "utf8", cwd: root });
        if (result.status !== 0) throw Error(command + " " + args.join(" ") + " failed");
        return result.stdout.trim();
    };
    const desktopRuntime = text("dotnet", ["--list-runtimes"]).split(/\r?\n/)
        .filter(line => line.startsWith("Microsoft.WindowsDesktop.App 10.")).map(line => line.split(" ")[1]).at(-1);
    const fonts = Object.fromEntries(["segoeui.ttf", "tahoma.ttf", "micross.ttf"].map(file => {
        const path = join(process.env.WINDIR ?? "C:/Windows", "Fonts", file);
        return [file, existsSync(path) ? sha256(path) : null];
    }));
    const display = text("powershell", ["-NoProfile", "-Command",
        "Add-Type -AssemblyName System.Windows.Forms; $s=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds; " +
        "(Get-CimInstance Win32_OperatingSystem).Caption + '|' + [Environment]::OSVersion.Version + '|' + $s.Width + 'x' + $s.Height"]).split("|");
    return {
        windows: display[0], windowsVersion: display[1], primaryScreen: display[2],
        sdk: text("dotnet", ["--version"]), desktopRuntime, dpi: systemDpi(), fonts
    };
}

// The DPI a per-monitor-aware process sees on the primary display. The fixture's own
// Load event reports the DPI it scaled to; the capture asserts the two agree.
function systemDpi() {
    const script = "Add-Type -Namespace W -Name U -MemberDefinition '[DllImport(\"user32.dll\")] public static extern uint GetDpiForSystem(); " +
        "[DllImport(\"user32.dll\")] public static extern bool SetProcessDpiAwarenessContext(System.IntPtr v);'; " +
        "[void][W.U]::SetProcessDpiAwarenessContext([IntPtr](-4)); [W.U]::GetDpiForSystem()";
    const result = spawnSync("powershell", ["-NoProfile", "-Command", script], { encoding: "utf8" });
    return Number(result.stdout.trim());
}

function sha256(path) {
    return createHash("sha256").update(readFileSync(path)).digest("hex");
}

function writeSummary(path) {
    const mark = { passed: "✅", failed: "❌", "not reached": "·" };
    const lines = [
        "# Stage 400 · WinForms fixture gates",
        "",
        "Generated by `npm run demo -- stage-400-winforms-reference-traces`. Do not edit by hand.",
        "",
        `Windows: ${environment.windows} ${environment.windowsVersion}, ${environment.dpi} DPI, ` +
        `.NET SDK ${environment.sdk}, Windows Desktop ${environment.desktopRuntime}` +
        (environment.edge ? `. Edge ${environment.edge}, supplied framework ${environment.suppliedFramework.version}, ` +
            `compiler built from \`src/\` tree \`${environment.compiler.sourceTree.slice(0, 10)}\` (sha256 \`${environment.compiler.sha256.slice(0, 16)}…\`).` : "."),
        "",
        "Gates: **compiles** (the self-hosted compiler accepted the publish in Edge) · **run** (the trace reached " +
        "`Application.Run`) · **window** (the form handle was created) · **paints** (the form painted) · **trace** " +
        "(the Edge trace matches the Windows reference). ✅ passed · ❌ failed · · not reached.",
        "",
        "| Fixture | Controls | Windows reference | x64 · x86 | " + gateNames.join(" | ") + " | Edge stop or first divergence |",
        "| --- | --- | --- | --- | " + gateNames.map(() => "---").join(" | ") + " | --- |"
    ];
    for (const result of results) {
        const reference = `[${result.windows.events} events](${result.windows.reference.replace(stage + "/", "")})`;
        const windows = [result.windows, result.windowsX86].map(capture => capture.matchesReference ? "✅" : "❌").join(" · ");
        const edge = result.edge;
        const cells = gateNames.map(name => edge ? mark[edge.gates[name]] : "—");
        const stop = edge ? (edge.stop ?? "matches").replaceAll("|", "\\|") : "Edge replay not run";
        lines.push(`| ${result.fixture} | ${result.controls} | ${reference} | ${windows} | ${cells.join(" | ")} | ${stop} |`);
    }
    lines.push("", "Windows reference counts every trace line the unchanged x64 apphost wrote, including Paint; " +
        "the linked file holds the compared events (decision 0115). x64 · x86 shows whether the x64 and win-x86 " +
        "apphosts of the same app reproduced that reference in this run.", "");
    writeFileSync(path, lines.join("\n"));
}
