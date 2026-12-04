import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root, run } from "../../scripts/toolchain.mjs";
import { unpackBundleImages } from "../stage-74-executable-entry/companions.mjs";

// Stage 853 (#232, lane C3b): which paint path WinForms takes. App/ calls ApplicationConfiguration.Initialize, as
// ReferenceForm does, and reports Application.RenderWithVisualStyles and each of its inputs as exit-code bits (see
// App/Program.cs). It creates no window, so the Windows x86 run opens nothing on the desktop. Edge runs the same
// publish as a trapping build (decision 0180) through the Stage 74 host and must return the same bits.
const stage = join(root, "demos", "stage-853-visual-styles-state");
const project = join(stage, "App", "VisualStylesState.csproj");

// The bundle format the trapping build's resource lookups read in owner order: legacy and module-origin (SMO1).
{
    const legacy = new Uint8Array([3, 0, 0, 0, 1, 2, 3, 2, 0, 0, 0, 4, 5]);
    assert.deepEqual(unpackBundleImages(legacy).map(image => [...image]), [[1, 2, 3], [4, 5]]);
    const origins = new Uint8Array([0, 0, 0, 0, 0x53, 0x4d, 0x4f, 0x31, 2, 0, 0, 0, 2, 0, 0, 0, 7, 8, 0x41, 0, 1, 0, 0, 0, 0, 0, 0, 0, 9]);
    assert.deepEqual(unpackBundleImages(origins).map(image => [...image]), [[7, 8], [9]]);
    assert.throws(() => unpackBundleImages(new Uint8Array([9, 0, 0, 0, 1])), /malformed bundle image range/);
}

// Windows x86: the bits the real CLR and comctl32/uxtheme give.
run("dotnet", ["build", "-c", "Release", project]);
const windows = spawnSync(wasm32Runtime().host, [join(stage, "App", "bin", "Release", "net10.0-windows", "VisualStylesState.dll")]);
assert.equal(windows.error, undefined, String(windows.error));
const expected = windows.status;
assert.ok(expected & 16, "Windows itself reports RenderWithVisualStyles false (" + expected + "); the reference frame assumes it on");

// Edge: the same publish through the Stage 74 host.
run(process.execPath, [join(root, "scripts", "winforms-traps.mjs"), "--app", project, "--timeout", "900", "--names"]);
const report = JSON.parse(readFileSync(join(root, "artifacts", "traps-VisualStylesState", "report.json"), "utf8"));
const edge = report.result?.exitCode;
const names = ["UseVisualStyles", "IsSupportedByOS", "IsEnabledByUser", "VisualStyleRenderer.IsSupported",
    "RenderWithVisualStyles", "VisualStyleState bit 0", "VisualStyleState bit 1", "PushButton.Default defined",
    "CheckBox.UncheckedNormal defined", "Module.Name is System.Windows.Forms.dll", "XPThemes.manifest stream",
    "XPThemes.manifest stream nonempty"];
const describe = bits => names.filter((_, i) => bits & (1 << i)).join(", ");
console.log("Windows x86: " + expected + " (" + describe(expected) + ")");
console.log("Edge " + report.edge + ": " + JSON.stringify(edge ?? report.result));
assert.equal(edge, expected, "Edge's visual-styles state differs from Windows: missing " +
    describe(expected & ~(edge ?? 0)) + "; extra " + describe((edge ?? 0) & ~expected));
