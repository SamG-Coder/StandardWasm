import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, readdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { openExecutable } from "../stage-73-executable-intake/loader/intake.mjs";
import { runManagedEntry, virtualExecutableDirectory } from "../stage-74-executable-entry/launch.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Decision 0232: the launcher sets hostfxr's APP_CONTEXT_BASE_DIRECTORY through "\0setAppContextData" before run.
// The app is launched as a WinForms app is, as a trapping build (decision 0180): AppContext.GetBaseDirectoryCore's
// Assembly.Location fallback is a located trap there, and the host property keeps it from running.
const stage = join(root, "demos/stage-806-host-app-context");
const evidence = join(root, "artifacts/stage-806-host-app-context");
const publish = join(evidence, "publish");
const exe = "HostAppContextProbe.exe";
const dll = "HostAppContextProbe.dll";
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
mkdirSync(evidence, { recursive: true });
run("dotnet", ["publish", join(stage, "App/HostAppContextProbe.csproj"), "-c", "Release", "--no-self-contained", "-o", publish]);

// The x86 CLR: hostfxr's base directory is the publish folder with its trailing separator.
const runtime = wasm32Runtime();
const native = spawnSync(runtime.host, ["exec", "--fx-version", runtime.version, join(publish, dll)], {
    cwd: evidence, windowsHide: true, encoding: "utf8"
});
if (native.error) throw native.error;
assert.equal(native.status, 0x5000 + (publish + "\\").length, native.stderr);

// The launcher: its launch directory (decision 0097) with the trailing separator, or a platform's own directory.
// The x86 shared framework assemblies the app reaches, supplied as a user supplies them (Stage 148).
const framework = ["System.Private.CoreLib", "System.Runtime"].map(name =>
    ({ path: name + ".dll", bytes: readFileSync(join(runtime.directory, name + ".dll")) }));
const files = readdirSync(publish).map(path => ({ path, bytes: readFileSync(join(publish, path)) }));
const selection = { ...openExecutable(files, exe), framework };
const node = await runManagedEntry(compiler, selection, { traps: true });
assert.equal(node.state, "finished", JSON.stringify(node));
assert.equal(node.exitCode, 0x5000 + (virtualExecutableDirectory + "\\").length);
const alternativeDirectory = "S:\\virtual\\package";
const override = await runManagedEntry(compiler, selection,
    { traps: true, win32FileSystem: { currentDirectory: alternativeDirectory } });
assert.equal(override.state, "finished", JSON.stringify(override));
assert.equal(override.exitCode, 0x5000 + (alternativeDirectory + "\\").length);

const server = await serveLaunch(0, compilerPath);
let browser;
try {
    browser = await chromium.launch({ channel: "msedge" });
    const page = await browser.newPage();
    await page.goto(server.url + "/?run&traps");
    await page.locator("#framework").setInputFiles(framework.map(({ path, bytes }) =>
        ({ name: path, mimeType: "application/octet-stream", buffer: bytes })));
    await page.locator("#files").setInputFiles(files.map(({ path }) => join(publish, path)));
    await page.waitForFunction(() => document.querySelector("#status").dataset.state === "ready");
    await page.getByRole("button", { name: "Run managed entry" }).click();
    await page.waitForFunction(() => ["finished", "unsupported", "framework-missing", "error"].includes(
        document.querySelector("#status").dataset.state), undefined, { timeout: 300000 });
    const status = page.locator("#status");
    const report = await status.textContent();
    assert.equal(await status.getAttribute("data-state"), "finished", report);
    const edge = JSON.parse(report);
    assert.equal(edge.exitCode, node.exitCode, report);
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        clr: runtime.version, native: native.status, nodeVersion: process.version,
        edgeVersion: browser.version(), node: node.exitCode, edge: edge.exitCode, override: override.exitCode,
        source: files.map(({ path, bytes }) => ({ path, sha256: createHash("sha256").update(bytes).digest("hex") }))
    }, null, 2) + "\n");
    console.log("AppContext.BaseDirectory read the host's APP_CONTEXT_BASE_DIRECTORY in Windows x86, Node and the Edge launch worker.");
} finally {
    await browser?.close();
    await server.close();
}
