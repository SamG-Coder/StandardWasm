import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { spawnSync } from "node:child_process";
import { root, run } from "../../scripts/toolchain.mjs";

// Stage 802 (#329 lane A): SystemEvents' LibraryImport stubs `short RegisterClassW(WNDCLASS*)` and
// `int PostMessageW(nint, int, nint, nint)` bind to the Win32 host (signed spellings of CsWin32's ushort ATOM, uint msg and
// WPARAM). No window is created, so the x86 CLR runs the apphost directly; Edge runs the same publish through
// winforms:traps' native trapping build and ?prebuilt path. The exit codes (one bit per check) must match.
const stage = join(root, "demos", "stage-802-system-events-stub-signatures");
const app = join(stage, "App", "SystemEventsStubs.csproj");
const output = join(root, "artifacts", "system-events-stub-signatures");
mkdirSync(output, { recursive: true });
const publish = join(mkdtempSync(join(output, "run-")), "clr");
run("dotnet", ["publish", app, "-c", "Release", "--no-self-contained", "-r", "win-x86", "-o", publish]);
const clr = spawnSync(join(publish, "SystemEventsStubs.exe"), [], { timeout: 30000 });
assert.equal(clr.error, undefined, "the CLR run failed: " + clr.error);
assert.equal(clr.status, 15, "the x86 CLR exit code " + clr.status + " (15: all four checks)");

run("node", [join(root, "scripts/winforms-traps.mjs"), "--app", app]);
const report = JSON.parse(readFileSync(join(root, "artifacts/traps-SystemEventsStubs/report.json"), "utf8"));
const result = report.result ?? {};
assert.equal(result.state, "finished", "Edge run " + result.state + (result.trap ? ": " + result.trap.message : ""));
assert.equal(result.exitCode, clr.status, "Edge exit code " + result.exitCode + ", the CLR " + clr.status);
console.log("The x86 CLR and Edge " + report.edge + " both exit with " + clr.status +
    ": SystemEvents-shaped RegisterClassW (short ATOM, sign-extended) and PostMessageW (int msg, nint wParam) bind to the Win32 host.");
