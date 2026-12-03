import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stages 497-499 (lane D2 of #329, decision 0170): the BUTTON and STATIC system classes as WinForms
// drives them. The Windows x86 CLR ran the fixture's exports (Stage 497's Controls.cs) against real
// user32 and comctl32 v6 on hidden controls under a hidden parent, and recorded every result, the
// parent's message log and printed pixels (<stage>/oracle.json; STANDARDWASM_RECORD_ORACLE=1
// re-records). Edge compiles the same DLL and replays each stage's operations through the Stage 74
// host, whose system classes are host window procedures.
// fixtureName is the fixture assembly's name (Stage 520 runs its own ChildPainting fixture). desktop makes
// the launch a desktop one (platform.win32Desktop), whose user32.dll module exports DefWindowProcW (Stage 522).
export async function runControlStage(stageName, summary, { fixtureName = "Controls", desktop = false } = {}) {
const stage = join(root, "demos", stageName);
const evidence = join(root, "artifacts", stageName);
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, fixtureName, runtime, [join(stage, "operations.json")]);
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));
const exportNames = [...new Set([...oracle.operations.map(({ call }) => call).filter(call => call !== "log" && call !== "pixels"),
    "LogCount", "LogField", "ClearLog", "PixelCount", "PixelAt", "InitStep"])];

async function exercise(compilerBytes, images, operations, names, instantiateManagedModule, createWindowState, desktop) {
    const { instance: { exports: tool } } = await WebAssembly.instantiate(compilerBytes);
    const encoder = new TextEncoder();
    function upload(bytes) {
        const target = tool.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) tool.SetByte(target, i, bytes[i]);
        return target;
    }
    const packed = new Uint8Array(images.reduce((size, image) => size + 4 + image.length, 0));
    let offset = 0;
    for (const image of images) {
        new DataView(packed.buffer).setUint32(offset, image.length, true);
        packed.set(image, offset + 4);
        offset += 4 + image.length;
    }
    const bundle = upload(packed), source = upload(images[0]);
    const row = name => tool.FindRow(source, upload(encoder.encode(name)));
    const parts = names.map(name => {
        const bytes = encoder.encode(name), record = new Uint8Array(8 + bytes.length);
        const view = new DataView(record.buffer);
        view.setUint32(0, row(name), true);
        view.setUint32(4, bytes.length, true);
        record.set(bytes, 8);
        return record;
    });
    const all = new Uint8Array(parts.reduce((size, part) => size + part.length, 0));
    let at = 0;
    for (const part of parts) { all.set(part, at); at += part.length; }
    const capacity = 1 << 22;
    const output = tool.CreateBytes(capacity), diagnostic = tool.CreateDiagnostic();
    const count = tool.CompileBundleDetailed(bundle, upload(all), output, diagnostic);
    if (count < 1 || count > capacity)
        throw Error("Fixture compilation " + count + " at " + [0, 1, 2].map(index => tool.ReadDiagnostic(diagnostic, index)));
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const windows = createWindowState();
    // The launch mount gives Init's cc6.manifest a place to live (Stages 393, 394 and 410).
    const directory = String.raw`C:\Users\Guest\AppData\Local\Temp\stage497`;
    const win32FileSystem = { currentDirectory: directory, longPathMount: { root: directory, entries: [] } };
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows, undefined, { win32FileSystem, win32Desktop: desktop });
    const results = [];
    for (const { call, args } of operations) {
        try {
            if (call === "log") {
                const entries = [];
                for (let i = 0; i < guest.LogCount(); i++) entries.push([0, 1, 2].map(field => guest.LogField(i, field)));
                guest.ClearLog();
                results.push(entries);
            } else if (call === "pixels") {
                results.push(Array.from({ length: guest.PixelCount() }, (_, i) => guest.PixelAt(i)));
            } else results.push(guest[call](...args) | 0);
        } catch (error) {
            results.push("threw " + String(error.message ?? error) + (guest.InitStep ? " (Init step " + guest.InitStep() + ")" : ""));
            break;
        }
    }
    return { results };
}

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const assets = new Map([["/fixture.dll", fixture], ...companions.map((bytes, i) => ["/companion-" + i + ".dll", bytes])]);
    await page.route("**/*.dll", route => {
        const bytes = assets.get(new URL(route.request().url()).pathname);
        return bytes ? route.fulfill({ body: bytes, contentType: "application/octet-stream" }) : route.continue();
    });
    await page.goto(server.url);
    const edge = await page.evaluate(async ({ source, operations, names, paths, desktop }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const { createWindowState } = await import("/launch/window-state.mjs");
        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), operations, names, instantiateManagedModule, createWindowState, desktop);
    }, { source: exercise.toString(), operations: oracle.operations.map(({ call, args }) => ({ call, args })), names: exportNames,
        paths: [...assets.keys()], desktop });

    writeFileSync(join(evidence, "edge-results.json"), JSON.stringify(edge, null, 1) + "\n");
    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], operation.expected,
            `Windows parity for operation ${index} (${operation.call} ${JSON.stringify(operation.args)})`);
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, os: oracle.os, edge: browser.version(),
        operations: oracle.operations.length
    }, null, 2) + "\n");
    console.log(`${summary} matched ${oracle.operations.length} Windows x86 operations in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
}
