import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { root, run } from "../../scripts/toolchain.mjs";

// Stage 852 (#232, lane C3b): ReferenceForm's paint path, ahead of WinForms startup. App/ shows Stage 72's unchanged
// form, pumps once and compares its client pixels and child windows with Stage 631's recording of the real app on
// Windows x86 (the exit code, see App/Program.cs). It runs as a trapping build (decision 0180) in Edge through the
// Stage 74 host, via `npm run winforms:traps -- --app`. Nothing runs on the Windows desktop: the reference is recorded.
//
// expected.json is where the paint path stands: either { exitCode: 0 } (every pixel and window matches), or the stop
// the run reaches now, { trap: { method, offset } } or { exitCode }. A run that gets further, or stops elsewhere,
// fails until expected.json records the new position, so each paint-path stop is found and listed in turn.
const stage = join(root, "demos", "stage-852-reference-form-paint");
const expected = JSON.parse(readFileSync(join(stage, "expected.json"), "utf8"));
run(process.execPath, [join(root, "scripts", "winforms-traps.mjs"), "--app", join(stage, "App", "ReferenceFormPaint.csproj"),
    "--timeout", "900", "--names"]);
const report = JSON.parse(readFileSync(join(root, "artifacts", "traps-ReferenceFormPaint", "report.json"), "utf8"));
const result = report.result ?? {};
const reached = result.trap ? { trap: { method: result.trap.method, offset: result.trap.offset } } :
    result.exitCode !== undefined ? { exitCode: result.exitCode } : { state: report.state, message: result.message };
console.log("ReferenceForm paint path in Edge " + report.edge + ": " + JSON.stringify(reached) +
    (result.exitCode > 0 ? " (" + (result.exitCode >> 3) + " pixels and " + (result.exitCode & 7) + " windows differ)" : ""));
assert.deepEqual(reached, expected.reached, "the paint path's position changed; update expected.json (" + expected.note + ")");
