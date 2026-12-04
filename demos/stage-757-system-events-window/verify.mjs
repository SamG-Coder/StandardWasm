import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { execFileSync } from "node:child_process";
import { root, run } from "../../scripts/toolchain.mjs";

// Stage 757 (#329 lane A, decision 0219): SystemEvents' hidden broadcast window without its ".NET SystemEvents" thread.
// The same [STAThread] executable runs on the x86 CLR, through Stage 401's Capture launcher on a private desktop that is
// never shown, and in Edge, through winforms:traps' native trapping build and ?prebuilt path. Both exit codes must match.
const stage = join(root, "demos", "stage-757-system-events-window");
const app = join(stage, "App", "SystemEventsWindow.csproj");
const output = join(root, "artifacts", "system-events-window");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

// The CLR: Capture starts the apphost suspended in a kill-on-close job on a private desktop and prints its exit code.
const capture = join(root, "demos/stage-401-winforms-startup-imports");
run("dotnet", ["build", "-c", "Release", join(capture, "Capture")]);
run("dotnet", ["build", "-c", "Release", join(stage, "NoHook")]);
const publish = join(evidence, "clr");
run("dotnet", ["publish", app, "-c", "Release", "--no-self-contained", "-r", "win-x86", "-o", publish]);
const clr = JSON.parse(execFileSync(join(capture, "Capture/bin/Release/net10.0-windows/StandardWasm.StartupImports.Capture.exe"),
    [join(publish, "SystemEventsWindow.exe"), join(stage, "NoHook/bin/Release/net10.0/StandardWasm.SystemEvents.NoHook.dll"),
        join(evidence, "trace.json"), "30"], { encoding: "utf8" }).trim().split("\n").pop());
assert.equal(clr.timedOut, false, "the CLR run timed out");

// Edge: the native trapping build, then the launcher's ?prebuilt run in hidden Edge.
run("node", [join(root, "scripts/winforms-traps.mjs"), "--app", app]);
const report = JSON.parse(readFileSync(join(root, "artifacts/traps-SystemEventsWindow/report.json"), "utf8"));
const result = report.result ?? {};
assert.equal(result.state, "finished", "Edge run " + result.state + (result.trap ? ": " + result.trap.message : ""));
assert.equal(result.exitCode, clr.exitCode, "Edge exit code " + result.exitCode + ", the CLR " + clr.exitCode);
console.log("The x86 CLR (private desktop) and Edge " + report.edge + " both exit with " + clr.exitCode +
    ": SystemEvents' window runs two posted callbacks with no \".NET SystemEvents\" thread (decision 0219).");
