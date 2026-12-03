// Records the unchanged Stage 72 reference app's frames on Windows x86 (Stages 631 and 632, #329).
// It publishes the app for win-x86 and runs it through Stage 401's Capture launcher, which starts it
// suspended in a kill-on-close job on a private CreateDesktop desktop. The launcher never switches to that
// desktop, so no window appears on screen. FrameHook (a DOTNET_STARTUP_HOOKS assembly) records the window
// tree and the form's client pixels at WinForms' first Application.Idle, and with script "interaction"
// after typing "Ada" and after clicking Apply too, then exits the app; with script "close" it then posts
// WM_CLOSE and records the window-lifetime messages and which windows remain when the app exits (Stage 633).
// Every run must agree.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { mkdtempSync, readFileSync } from "node:fs";
import { release, version } from "node:os";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";

export function captureReferenceFrames({ script, runs = 3, timeoutSeconds = 60, architecture = "win-x86" }) {
    if (process.platform !== "win32") throw Error("Capturing the reference frames requires Windows.");
    const stage = join(root, "demos/stage-631-reference-form-frame");
    const launcherStage = join(root, "demos/stage-401-winforms-startup-imports");
    const run = (command, args) => {
        const result = spawnSync(command, args, { stdio: "inherit", windowsHide: true });
        if (result.status !== 0) throw Error(command + " " + args.join(" ") + " exited with " + result.status);
    };
    const evidence = mkdtempSync(join(root, "artifacts", "reference-form-frames-"));
    run("dotnet", ["build", "-c", "Release", join(stage, "FrameHook")]);
    run("dotnet", ["build", "-c", "Release", join(launcherStage, "Capture")]);
    const hook = join(stage, "FrameHook/bin/Release/net10.0/StandardWasm.ReferenceFrame.Hook.dll");
    const launcher = join(launcherStage, "Capture/bin/Release/net10.0-windows/StandardWasm.StartupImports.Capture.exe");
    const publish = join(evidence, architecture);
    run("dotnet", ["publish", "demos/stage-72-winforms-windows-reference/App/WinFormsReference.csproj", "-c", "Release",
        "--no-self-contained", "-r", architecture, "-o", publish]);

    const recordings = [];
    for (let i = 1; i <= runs; i++) {
        const trace = join(evidence, `frames-${i}.json`);
        const launch = spawnSync(launcher, [join(publish, "WinFormsReference.exe"), hook, trace, String(timeoutSeconds), ...(script ? [script] : [])],
            { encoding: "utf8", windowsHide: true });
        const outcome = JSON.parse(launch.stdout.trim().split(/\r?\n/).at(-1));
        assert.equal(outcome.timedOut, false, `run ${i} timed out`);
        const recorded = JSON.parse(readFileSync(trace, "utf8"));
        assert.equal(recorded.error, undefined, recorded.error);
        assert.equal(outcome.exitCode, 0, `run ${i} exited with ${outcome.exitCode}`);
        assert.equal(recorded.pointerSize, architecture === "win-x86" ? 4 : 8, "the frames must come from the " + architecture + " app");
        for (const frame of recorded.frames)
            // 0x5A5A5A5A prefilled the capture bitmap: any left means part of the client was never read.
            assert.ok(!frame.client.runs.some((value, index) => index % 2 === 0 && value === 0x5a5a5a5a), `run ${i} left unread pixels`);
        recorded.exitCode = outcome.exitCode;
        recordings.push(recorded);
        console.log(`run ${i}: ${recorded.frames.map(frame => frame.step).join(", ")}, ${outcome.milliseconds} ms`);
    }
    // Control ids are WinForms' per-run handles, not stable, so they are left out.
    const frames = recordings.map(recorded => recorded.frames.map(({ step, tree, client }) =>
        ({ step, tree: tree.map(({ id, ...rest }) => rest), client })));
    for (const other of frames.slice(1)) assert.deepEqual(other, frames[0], "the frames varied between runs");
    for (const other of recordings.slice(1)) {
        // EM_GETSEL's wParam is a pointer into the app's stack, so only the message sequence is compared there.
        const shape = recorded => recorded.close?.map(([window, message, wParam]) => [window, message, message === 0xb0 ? 0 : wParam]);
        assert.deepEqual(shape(other), shape(recordings[0]), "the close messages varied between runs");
        assert.deepEqual(other.alive, recordings[0].alive, "the windows left after the close varied between runs");
    }
    const dll = readFileSync(join(publish, "WinFormsReference.dll"));
    console.log("Evidence at " + evidence);
    return {
        recording: {
            recorded: new Date().toISOString().slice(0, 10), windows: release() + " " + version(), runtime: recordings[0].runtime,
            dpi: recordings[0].dpi, runs, app: { file: "WinFormsReference.dll", sha256: createHash("sha256").update(dll).digest("hex") }
        },
        frames: frames[0],
        ...(recordings[0].close ? { close: recordings[0].close, alive: recordings[0].alive, exitCode: recordings[0].exitCode } : {})
    };
}
