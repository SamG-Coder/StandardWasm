// Stage 631 (#329, lane C3b): re-records the Stage 72 reference app's first frame on Windows x86.
//   node demos/stage-631-reference-form-frame/capture.mjs
// It publishes the unchanged app for win-x86 and runs it through Stage 401's Capture launcher, which starts
// it suspended in a kill-on-close job on a private CreateDesktop desktop. The launcher never switches to that
// desktop, so no window appears on screen. FrameHook (a DOTNET_STARTUP_HOOKS assembly) records the window
// tree and the form's client pixels at WinForms' first Application.Idle and exits the app. Three runs must
// agree before recorded/reference-frame.win-x86.json is written. verify.mjs only reads the recording.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { release, version } from "node:os";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";

if (process.platform !== "win32") throw Error("Capturing the reference frame requires Windows.");
const stage = join(root, "demos/stage-631-reference-form-frame");
const launcherStage = join(root, "demos/stage-401-winforms-startup-imports");
const runs = 3, timeoutSeconds = 60;
const run = (command, args) => {
    const result = spawnSync(command, args, { stdio: "inherit", windowsHide: true });
    if (result.status !== 0) throw Error(command + " " + args.join(" ") + " exited with " + result.status);
};

const evidence = mkdtempSync(join(root, "artifacts", "reference-form-frame-"));
run("dotnet", ["build", "-c", "Release", join(stage, "FrameHook")]);
run("dotnet", ["build", "-c", "Release", join(launcherStage, "Capture")]);
const hook = join(stage, "FrameHook/bin/Release/net10.0/StandardWasm.ReferenceFrame.Hook.dll");
const launcher = join(launcherStage, "Capture/bin/Release/net10.0-windows/StandardWasm.StartupImports.Capture.exe");
const publish = join(evidence, "win-x86");
run("dotnet", ["publish", "demos/stage-72-winforms-windows-reference/App/WinFormsReference.csproj", "-c", "Release",
    "--no-self-contained", "-r", "win-x86", "-o", publish]);

const frames = [];
for (let i = 1; i <= runs; i++) {
    const trace = join(evidence, `frame-${i}.json`);
    const launch = spawnSync(launcher, [join(publish, "WinFormsReference.exe"), hook, trace, String(timeoutSeconds)], { encoding: "utf8", windowsHide: true });
    const outcome = JSON.parse(launch.stdout.trim().split(/\r?\n/).at(-1));
    assert.equal(outcome.timedOut, false, `run ${i} timed out`);
    assert.equal(outcome.exitCode, 0, `run ${i} exited with ${outcome.exitCode}`);
    const frame = JSON.parse(readFileSync(trace, "utf8"));
    assert.equal(frame.error, undefined, frame.error);
    assert.equal(frame.pointerSize, 4, "the frame must come from the win-x86 app");
    // 0x5A5A5A5A prefilled the capture bitmap: any left means part of the client was never read.
    assert.ok(!frame.client.runs.some((value, index) => index % 2 === 0 && value === 0x5a5a5a5a), `run ${i} left unread pixels`);
    frames.push(frame);
    console.log(`run ${i}: ${frame.tree.length} windows, ${frame.client.width} x ${frame.client.height}, ${outcome.milliseconds} ms`);
}
for (const other of frames.slice(1)) {
    assert.deepEqual(other.tree.map(({ id, ...rest }) => rest), frames[0].tree.map(({ id, ...rest }) => rest), "the window tree varied between runs");
    assert.deepEqual(other.client, frames[0].client, "the frame varied between runs");
}
const dll = readFileSync(join(publish, "WinFormsReference.dll"));
writeFileSync(join(stage, "recorded/reference-frame.win-x86.json"), JSON.stringify({
    recording: {
        recorded: new Date().toISOString().slice(0, 10), windows: release() + " " + version(), runtime: frames[0].runtime, dpi: frames[0].dpi,
        runs, app: { file: "WinFormsReference.dll", sha256: createHash("sha256").update(dll).digest("hex") }
    },
    // Control ids are WinForms' per-run handles, not stable, so they are left out.
    tree: frames[0].tree.map(({ id, ...rest }) => rest),
    client: frames[0].client
}) + "\n");
console.log("Wrote recorded/reference-frame.win-x86.json from " + evidence);
