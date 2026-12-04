import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { spawnSync } from "node:child_process";
import { root, run } from "../../scripts/toolchain.mjs";

// Stage 759 (#329 lane A): LibraryImport stubs in SystemEvents' spelling ("kernel32.dll", int for DWORD) bind to the
// Win32 host's existing GetModuleHandleW, GetCurrentThreadId, RegisterWindowMessageW and GetWindowThreadProcessId.
// None of the kernels creates a window, so the x86 CLR runs the apphost directly. Edge runs the same publish through
// winforms:traps' native trapping build and ?prebuilt path. The exit codes (one bit per kernel) must match.
const stage = join(root, "demos", "stage-759-library-import-win32-stubs");
const app = join(stage, "App", "LibraryImportStubs.csproj");
const output = join(root, "artifacts", "library-import-win32-stubs");
mkdirSync(output, { recursive: true });
const publish = join(mkdtempSync(join(output, "run-")), "clr");
run("dotnet", ["publish", app, "-c", "Release", "--no-self-contained", "-r", "win-x86", "-o", publish]);
const clr = spawnSync(join(publish, "LibraryImportStubs.exe"), [], { timeout: 30000 });
assert.equal(clr.error, undefined, "the CLR run failed: " + clr.error);
assert.equal(clr.status, 15, "the x86 CLR exit code " + clr.status + " (15: all four kernels)");

run("node", [join(root, "scripts/winforms-traps.mjs"), "--app", app]);
const report = JSON.parse(readFileSync(join(root, "artifacts/traps-LibraryImportStubs/report.json"), "utf8"));
const result = report.result ?? {};
assert.equal(result.state, "finished", "Edge run " + result.state + (result.trap ? ": " + result.trap.message : ""));
assert.equal(result.exitCode, clr.status, "Edge exit code " + result.exitCode + ", the CLR " + clr.status);
console.log("The x86 CLR and Edge " + report.edge + " both exit with " + clr.status + ": LibraryImport stubs of " +
    "GetModuleHandleW, GetCurrentThreadId, RegisterWindowMessageW and GetWindowThreadProcessId bind to the Win32 host.");
