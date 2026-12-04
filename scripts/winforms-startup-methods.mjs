// The trapped methods the unchanged WinForms reference app (Stage 72) actually executes at startup (#329, #232).
//
//   node scripts/winforms-startup-methods.mjs [--traps <traps.json>] [--delay <ms>]
//
// 1. Publishes Stage 72's app for win-x86, the x86 framework the native trapping build compiles, so CoreLib
//    and WinForms are the same images the trap list names.
// 2. Runs it once under .NET with every method JIT-compiled (DOTNET_ReadyToRun=0, DOTNET_TieredPGO=0) and the
//    JIT's per-method summary written to a file (DOTNET_JitStdOutFile, DOTNET_JitDisasmSummary=1). The file's
//    order is first-execution order. The IdleExitHook startup hook ends the app `--delay` ms after its first
//    Application.Idle (default 5000), once the form is shown.
//    The app runs through Stage 401's Capture launcher (owner direction on #329): on a private CreateDesktop
//    desktop that is never switched to, suspended inside a kill-on-close job, under a hard timeout. No window
//    appears on the user's desktop, taskbar or Alt+Tab.
// 3. Intersects the executed methods with a trapping build's traps.json (default: artifacts/winforms-traps/native, from
//    `npm run winforms:traps`; its report.json also works, without categories) and writes artifacts/winforms-startup-methods/startup-traps.{json,md}: the
//    trapped methods in first-execution order, each with its trap site, IL offset, status and category.
//
// Matching is by declaring type and method name; the JIT summary carries no metadata tokens. When a type has
// several trapped overloads of an executed name, each is listed and marked as an overload match.
import { mkdirSync, readFileSync, existsSync, rmSync } from "node:fs";
import { join, resolve } from "node:path";
import { writeFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { root, run } from "./toolchain.mjs";

if (process.platform !== "win32") throw Error("The startup trace runs the Windows app; use Windows.");
const option = (name, fallback) => { const at = process.argv.indexOf(name); return at > 0 ? process.argv[at + 1] : fallback; };
const nativeTraps = join(root, "artifacts/winforms-traps/native/traps.json");
const trapsPath = resolve(option("--traps", existsSync(nativeTraps) ? nativeTraps : join(root, "artifacts/winforms-traps/report.json")));
const delay = Number(option("--delay", "5000"));
if (!existsSync(trapsPath)) throw Error("No trap list at " + trapsPath + "; run npm run winforms:traps first or pass --traps.");
const output = join(root, "artifacts", "winforms-startup-methods");
mkdirSync(output, { recursive: true });

const capture = join(root, "demos/stage-401-winforms-startup-imports/Capture");
const hookProject = join(root, "scripts/winforms-startup-methods/IdleExitHook");
run("dotnet", ["build", "-c", "Release", capture]);
run("dotnet", ["build", "-c", "Release", hookProject]);
const launcher = join(capture, "bin/Release/net10.0-windows/StandardWasm.StartupImports.Capture.exe");
const hook = join(hookProject, "bin/Release/net10.0/StandardWasm.IdleExitHook.dll");
const publish = join(output, "publish");
run("dotnet", ["publish", join(root, "demos/stage-72-winforms-windows-reference/App/WinFormsReference.csproj"),
    "-c", "Release", "--no-self-contained", "-r", "win-x86", "-o", publish]);

const jitFile = join(output, "jit.txt");
rmSync(jitFile, { force: true });
const environment = { ...process.env, DOTNET_ReadyToRun: "0", DOTNET_TieredPGO: "0", DOTNET_JitStdOutFile: jitFile,
    DOTNET_JitDisasmSummary: "1", STANDARDWASM_IDLE_EXIT_MS: String(delay) };
const launched = spawnSync(launcher, [join(publish, "WinFormsReference.exe"), hook, join(output, "unused.json"), "120"],
    { env: environment, encoding: "utf8" });
const outcome = (launched.stdout || "").trim();
console.log("Capture: " + outcome + (launched.stderr ? " " + launched.stderr.trim() : ""));
if (!existsSync(jitFile)) throw Error("The app wrote no JIT summary; check the Capture outcome above.");

// "   12: JIT compiled System.Windows.Forms.Application:Run(System.Windows.Forms.Form) [Tier0, IL size=29, ...]"
// The launcher is a .NET program too and inherits the same variables, so the file holds one numbered sequence per
// process, possibly interleaved. Each line continues the sequence whose last number is one less; the app's is the
// sequence that compiles WinFormsReference.Program::Main.
const sequences = [];
let lineCount = 0;
for (const line of readFileSync(jitFile, "utf8").split(String.fromCharCode(10))) {
    const match = /^\s*(\d+): JIT compiled (.+?) \[/.exec(line);
    if (!match) continue;
    const number = Number(match[1]);
    // Prefer the most recently extended candidate: the launcher waits while the app runs, so a number both
    // sequences could continue belongs to the one that is writing.
    let sequence = null;
    for (const candidate of sequences)
        if (candidate.last === number - 1 && (!sequence || candidate.touched > sequence.touched)) sequence = candidate;
    if (!sequence || number === 1) { sequence = { last: 0, touched: 0, methods: [] }; sequences.push(sequence); }
    sequence.last = number;
    sequence.touched = ++lineCount;
    sequence.methods.push(match[2]);
}
const appSequence = sequences.find(sequence => sequence.methods.some(text => memberKey(text) === "WinFormsReference.Program::Main"));
if (!appSequence) throw Error("The JIT summary has no WinFormsReference.Program::Main; the app did not start.");
const executed = [];
const seen = new Set();
for (const text of appSequence.methods) {
    const key = memberKey(text);
    if (!key || seen.has(key)) continue;
    seen.add(key);
    executed.push({ key, jit: text });
}

// "Ns.Outer`1[System.__Canon]+Inner:Method(args):this" -> "Ns.Outer`1/Inner::Method"
function memberKey(text) {
    const open = text.indexOf("(");
    const head = open < 0 ? text : text.slice(0, open);
    let type = "", depth = 0;
    for (const ch of head) {
        if (ch === "[") { depth++; continue; }
        if (ch === "]") { depth--; continue; }
        if (depth === 0) type += ch;
    }
    const colon = type.lastIndexOf(":");
    if (colon < 0) return null;
    return type.slice(0, colon).replaceAll("+", "/") + "::" + type.slice(colon + 1);
}

// The CLR runs host startup (AppContext.Setup, EventSource, QCall helpers) before the app's Main; the browser
// launch takes its own path there, so each hit records whether it ran before Main was first compiled.
const mainOrder = executed.findIndex(method => method.key === "WinFormsReference.Program::Main") + 1;
const parsed = JSON.parse(readFileSync(trapsPath, "utf8"));
// A trapping build's traps.json, or winforms:traps' report.json (its result.traps, without categories).
const report = parsed.traps ? parsed : { traps: parsed.result.traps, stop: parsed.result.stop, status: parsed.result.compilerStatus };
const byMethod = new Map();
for (const trap of report.traps) {
    const token = /\(([^,]+), MethodDef (0x[0-9A-Fa-f]+)\)/.exec(trap.message || "");
    const entry = { method: trap.method, site: trap.site, offset: trap.offset, status: trap.status ?? null, category: trap.category ?? "",
        detail: trap.detail ?? "", assembly: token ? token[1] : null, token: token ? token[2] : null };
    if (!byMethod.has(trap.method)) byMethod.set(trap.method, []);
    byMethod.get(trap.method).push(entry);
}
const hits = [];
for (const [order, method] of executed.entries()) {
    const traps = byMethod.get(method.key);
    if (!traps) continue;
    for (const trap of traps)
        hits.push({ order: order + 1, beforeMain: mainOrder > 0 && order + 1 < mainOrder, executed: method.jit,
            overloadMatch: traps.length > 1, ...trap });
}
writeFileSync(join(output, "startup-traps.json"), JSON.stringify({ traps: trapsPath, trapCount: report.traps.length,
    executedMethods: executed.length, mainOrder, capture: outcome, delay, hits }, null, 2) + "\n");
 const rows = hits.map(hit => "| " + hit.order + (hit.beforeMain ? " (before Main)" : "") + " | `" + hit.method + "` | " + (hit.assembly ? hit.assembly + " " + hit.token : "") +
    " | `" + hit.site + "` @" + hit.offset + " | " + hit.status + " | " + hit.category + (hit.detail ? " (" + hit.detail + ")" : "") +
    (hit.overloadMatch ? " · overload match" : "") + " |");
writeFileSync(join(output, "startup-traps.md"), "| First JIT | Trapped method | Token | Trap site | Status | Category |\n" +
    "| --- | --- | --- | --- | --- | --- |\n" + rows.join("\n") + "\n");
console.log(executed.length + " methods executed before exit (Main first compiled at " + mainOrder + "); " + hits.length +
    " trap entries executed (" + hits.filter(hit => !hit.beforeMain).length + " from Main on), of " + report.traps.length +
    " in the trap list. Results in " + output);
