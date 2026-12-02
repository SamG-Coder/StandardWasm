// Stage 401 (#329, lane F): the native entries the unchanged Stage 72 reference app binds from just
// before Main to WinForms' first Application.Idle, recorded once on Windows, diffed against the
// entries the browser launch registry answers.
//
//   node demos/stage-401-winforms-startup-imports/run.mjs                    # Node only: read the recordings, diff
//   node demos/stage-401-winforms-startup-imports/run.mjs --capture-windows  # re-record on Windows (opt-in)
//
// The default path reads recorded/*.json and never starts the app, a window, a browser or a desktop.
// --capture-windows is the only path that runs the real app, and it runs it only through
// Capture/Program.cs: on a private CreateDesktop desktop that is never switched to, inside a
// kill-on-close job, with a hard timeout (owner direction and conditions on #329, 2026-12-03).
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { release, version } from "node:os";
import { join } from "node:path";
import { root, run } from "../../scripts/toolchain.mjs";
import { normalizeDll } from "../../scripts/native-imports.mjs";
import { checkMirror, createServedBy } from "./registry-keys.mjs";

const stage = join(root, "demos/stage-401-winforms-startup-imports");
const architectures = [["x64", []], ["win-x86", ["-r", "win-x86"]]];
const runs = 3, timeoutSeconds = 60;
// Recording modes: the startup trace stops at the first idle; the interaction trace continues through
// the posted type, click and close steps (StartupHook/Interaction.cs) until the process exits.
const modes = [
    { name: "startup-imports", script: null, ends: "first-idle",
        method: "Stage 401 startup hook (GetProcAddress import slot) on a private desktop; first-use order up to the first Application.Idle" },
    { name: "interaction", script: "interaction", ends: "process-exit",
        method: "Stage 401 startup hook on a private desktop; first-use order through posted type, click and close steps until process exit" }
];
const only = process.argv.find(arg => arg.startsWith("--only="))?.slice("--only=".length);

if (process.argv.includes("--capture-windows")) capture();
diff();

function capture() {
    if (process.platform !== "win32") throw Error("Capturing the startup imports requires Windows.");
    const evidence = mkdtempSync(join(root, "artifacts", "winforms-startup-imports-"));
    console.log("Capture evidence at " + evidence);
    run("dotnet", ["build", "-c", "Release", join(stage, "StartupHook")]);
    run("dotnet", ["build", "-c", "Release", join(stage, "Capture")]);
    const hook = join(stage, "StartupHook/bin/Release/net10.0/StandardWasm.StartupImports.Hook.dll");
    const launcher = join(stage, "Capture/bin/Release/net10.0-windows/StandardWasm.StartupImports.Capture.exe");
    const app = "demos/stage-72-winforms-windows-reference/App/WinFormsReference.csproj";
    for (const [name, rid] of architectures) {
        const publish = join(evidence, name);
        run("dotnet", ["publish", app, "-c", "Release", "--no-self-contained", ...rid, "-o", publish]);
        const exe = join(publish, "WinFormsReference.exe");
        for (const mode of modes.filter(mode => !only || mode.name === only)) record(mode, name, exe, publish, evidence, hook, launcher);
    }
}

function record(mode, name, exe, publish, evidence, hook, launcher) {
    {
        const traces = [], durations = [];
        for (let i = 1; i <= runs; i++) {
            const trace = join(evidence, `${mode.name}-${name}-${i}.json`);
            const launch = spawnSync(launcher, [exe, hook, trace, String(timeoutSeconds), ...(mode.script ? [mode.script] : [])], { encoding: "utf8", windowsHide: true });
            const outcome = JSON.parse(launch.stdout.trim().split(/\r?\n/).at(-1));
            assert.equal(outcome.timedOut, false, `${name} run ${i} timed out after ${timeoutSeconds} s`);
            assert.equal(outcome.exitCode, 0, `${name} run ${i} exited with ${outcome.exitCode}`);
            const recorded = JSON.parse(readFileSync(trace, "utf8"));
            assert.equal(recorded.error, undefined, recorded.error);
            assert.equal(recorded.truncated, false, `${name} run ${i} trace was truncated`);
            assert.ok(recorded.events.some(event => event.marker === mode.ends), `${mode.name} ${name} run ${i} never reached ${mode.ends}`);
            traces.push(recorded);
            durations.push(outcome.milliseconds);
            console.log(`${mode.name} ${name} run ${i}: ${recorded.events.filter(event => event.module !== undefined).length} bindings, ${outcome.milliseconds} ms`);
        }
        // The ordered list must be stable before it can serve as a reference.
        for (const other of traces.slice(1)) assert.deepEqual(other.events, traces[0].events, `${name}: the binding order varied between runs`);
        const dll = readFileSync(join(publish, "WinFormsReference.dll"));
        writeFileSync(join(stage, `recorded/${mode.name}.${name}.json`), JSON.stringify({
            recording: {
                recorded: new Date().toISOString().slice(0, 10), windows: release() + " " + version(),
                sdk: spawnSync("dotnet", ["--version"], { encoding: "utf8" }).stdout.trim(), runtime: traces[0].runtime,
                pointerSize: traces[0].pointerSize, runs, durationsMs: durations,
                app: { file: "WinFormsReference.dll", sha256: createHash("sha256").update(dll).digest("hex") },
                method: mode.method
            },
            events: traces[0].events
        }, null, 1) + "\n");
    }
}

function diff() {
    checkMirror(readFileSync(join(root, "demos/stage-74-executable-entry/resource-host.mjs"), "utf8"));
    const servedBy = createServedBy();
    const lines = ["# Stage 401 · WinForms startup imports against the browser hosts", "",
        "Generated by `node demos/stage-401-winforms-startup-imports/run.mjs` from the recordings in",
        "[recorded/](recorded/). Each row is one native entry the unchanged Stage 72 reference app bound, in",
        "first-use order. **Browser host** says which host answers the entry ([registry-keys.mjs](registry-keys.mjs)):",
        "`registry` (typed native imports), `win32` (the compiler's named `standardwasm:win32` imports),",
        "`windows-version`, or `compiler` (an allocator the compiler lowers onto the native heap, decision 0138);",
        "**missing** means none does. An entry can appear more than once, because each P/Invoke",
        "stub binds separately.", ""];
    const summary = [];
    // Startup: from just before Main to the first Application.Idle; the context column is the last
    // assembly loaded. Interaction: only the bindings after the first idle; the context column is the
    // step that caused them.
    for (const mode of modes) {
        for (const [name] of architectures) {
            const file = join(stage, `recorded/${mode.name}.${name}.json`);
            if (!existsSync(file)) continue;
            const recorded = JSON.parse(readFileSync(file, "utf8"));
            const { recording } = recorded;
            const interaction = mode.name === "interaction";
            let context = interaction ? "(before first idle)" : "(hook)", order = 0, counting = !interaction;
            const rows = [];
            for (const event of recorded.events) {
                if (event.marker) {
                    if (!interaction && event.marker.startsWith("assembly:")) context = event.marker.slice(9);
                    // Between the first idle and the first step the hook itself sets up (reflection, the
                    // step-timeout Timer), so those bindings are attributed to it, not to the app.
                    if (interaction && event.marker === "first-idle") { counting = true; context = "hook setup"; }
                    if (interaction && event.marker.startsWith("step:")) context = event.marker.slice(5);
                    if (interaction && event.marker === "process-exit") context = "exit";
                    continue;
                }
                if (!counting) continue;
                const module = normalizeDll(event.module), key = module + "!" + event.entry;
                rows.push({ order: ++order, key, found: event.found, context, host: servedBy(module, event.entry) });
            }
            const distinct = new Map(rows.map(row => [row.key, row.host]));
            const firstContext = new Map(rows.map(row => [row.key, row.context]).reverse());
            const missing = [...distinct].filter(([, host]) => !host).map(([key]) => key);
            // In the interaction trace, the step that first bound each missing entry; "hook setup" ones
            // come from the hook's own timer and reflection, not from the app.
            const label = key => "`" + key + "`" + (interaction ? " (" + firstContext.get(key) + ")" : "");
            const appMissing = interaction ? missing.filter(key => firstContext.get(key) !== "hook setup").length : missing.length;
            summary.push(`${mode.name} ${name}: ${rows.length} bindings, ${distinct.size} distinct, ${distinct.size - missing.length} served, ${missing.length} missing` +
                (interaction ? ` (${appMissing} from app steps)` : ""));
            lines.push(`## ${interaction ? "Interaction" : "Startup"} · ${name}`, "",
                interaction ? "Bindings after the first idle, while the hook types `Ada`, clicks Apply and closes the form with posted messages ([Interaction.cs](StartupHook/Interaction.cs))." :
                    "Bindings from just before `Main` to the first `Application.Idle`.", "",
                `Recorded ${recording.recorded} on Windows ${recording.windows}, SDK ${recording.sdk}, ${recording.runtime}, ` +
                `${recording.runs} identical runs (${recording.durationsMs.join(", ")} ms). App SHA-256 \`${recording.app.sha256.slice(0, 16)}…\`.`, "",
                `${rows.length} bindings of ${distinct.size} distinct entries: ${distinct.size - missing.length} answered by a browser host, **${missing.length} missing**` +
                    (interaction ? `, of which **${appMissing}** come from the app's type, click and close steps.` : "."), "",
                "Missing, in first-use order: " + (missing.length ? missing.map(label).join(", ") : "none") + ".", "",
                `| # | Entry | Found on Windows | Browser host | ${interaction ? "Step" : "After"} |`, "| ---: | --- | --- | --- | --- |",
                ...rows.map(row => `| ${row.order} | \`${row.key}\` | ${row.found ? "yes" : "no"} | ${row.host ?? "**missing**"} | ${row.context} |`), "");
        }
    }
    lines.push("## Limitations", "",
        "- First binding only: an entry appears once per stub, at its first use, with no call counts or arguments.",
        "- Only entries the runtime resolves through `GetProcAddress` (P/Invoke stubs and `NativeLibrary.GetExport`). " +
        "Native-to-native calls (user32 calling gdi32) and the runtime's own static imports are out of scope.",
        "- The hook subscribes to `Application.Idle` when System.Windows.Forms loads, which creates the UI thread's " +
        "WinForms ThreadContext earlier than the app would; the `idle-subscribed` marker in the recordings shows where.",
        "- Interaction input is posted messages, not hardware input: no cursor tracking, hover, IME or real key state.",
        "- An answered entry may still report a located diagnostic for arguments its host does not support. The `win32` match is by entry name, as the compiler routes named Win32 imports.", "");
    writeFileSync(join(stage, "results.md"), lines.join("\n"));
    console.log("Stage 401: " + summary.join("; ") + ". Wrote results.md.");
}
