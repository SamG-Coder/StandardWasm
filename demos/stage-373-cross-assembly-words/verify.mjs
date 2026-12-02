import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 373 (#329 lane C, decision 0107): one-word values that are TypeRefs into another
// assembly. Library B (CrossAssemblyWords) declares user32 entries with HWND (void*), BOOL,
// WPARAM, LPARAM and LRESULT from library A (WinWords), and string words (PCWSTR/PWSTR char*,
// PSTR byte*) that cross as addresses. Edge replays the recorded Windows x86 results (one hidden
// popup and child, plus window-free string helpers).
const stage = join(root, "demos/stage-373-cross-assembly-words");
const evidence = join(root, "artifacts/stage-373-cross-assembly-words");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "CrossAssemblyWords", runtime);
const words = readFileSync(join(stage, "Fixture/bin/Release/net10.0/WinWords.dll"));
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

async function exercise(compilerBytes, images, oracle, instantiateManagedModule, createWindowState) {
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
    function manifest(names) {
        const parts = names.map(name => {
            const bytes = encoder.encode(name), record = new Uint8Array(8 + bytes.length);
            new DataView(record.buffer).setUint32(0, row(name), true);
            new DataView(record.buffer).setUint32(4, bytes.length, true);
            record.set(bytes, 8);
            return record;
        });
        const all = new Uint8Array(parts.reduce((size, part) => size + part.length, 0));
        let at = 0;
        for (const part of parts) { all.set(part, at); at += part.length; }
        return upload(all);
    }
    const capacity = 1 << 22;
    const output = tool.CreateBytes(capacity), diagnostic = tool.CreateDiagnostic();
    const location = () => [0, 1, 2].map(index => tool.ReadDiagnostic(diagnostic, index));
    const count = tool.CompileBundleDetailed(bundle, manifest(["Exists", "Parent", "Send", "SavedError", "SetSavedError",
        "NextOffset", "UpperWide", "UpperNarrow"]),
        output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);

    const windows = createWindowState();
    const handles = { invalid: -99 };
    handles.A = windows.register(0x80000000, (msg, wParam) => msg === 0x8001 ? (wParam * 2 + 1) | 0 : 0);
    handles.C = windows.register(0x40000000, (msg, wParam) => msg === 0x8001 ? (wParam * 2 + 1) | 0 : 0,
        { parent: handles.A, id: 7 });
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
    const name = hwnd => hwnd === 0 ? "zero" : ["A", "C"].find(key => handles[key] === hwnd) ?? "unknown";
    const results = oracle.operations.map(op => {
        if (op.kind === "next") return { result: guest.NextOffset(op.target === "terminator" ? 0 : 2) };
        if (op.kind === "upper-wide") return { result: guest.UpperWide() };
        if (op.kind === "upper-narrow") return { result: guest.UpperNarrow() };
        const hwnd = handles[op.target];
        if (op.kind === "exists") return { result: guest.Exists(hwnd) };
        guest.SetSavedError(789);
        if (op.kind === "parent") {
            const parent = name(guest.Parent(hwnd));
            return { parent, error: guest.SavedError() };
        }
        const result = guest.Send(hwnd, 0x8001, 20, 0);
        return { result, error: guest.SavedError() };
    });
    return { results, imports };
}

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const images = [fixture, words, ...companions];
    const assets = new Map(images.map((bytes, i) => ["/image-" + i + ".dll", bytes]));
    await page.route("**/*.dll", route => {
        const bytes = assets.get(new URL(route.request().url()).pathname);
        return bytes ? route.fulfill({ body: bytes, contentType: "application/octet-stream" }) : route.continue();
    });
    await page.goto(server.url);
    const edge = await page.evaluate(async ({ source, oracle, paths }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const { createWindowState } = await import("/launch/window-state.mjs");
        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), oracle, instantiateManagedModule, createWindowState);
    }, { source: exercise.toString(), oracle, paths: [...assets.keys()] });
    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], operation.expected, `Windows parity for ${operation.kind} ${operation.target}`);
    for (const name of ["GetParent", "SendMessageW", "CharNextW", "CharUpperBuffW", "CharUpperBuffA"])
        assert.ok(edge.imports.includes("native:USER32.dll/" + name), name + " crosses the typed table");
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ compiler: sha256(compiler), fixture: sha256(fixture),
        words: sha256(words), clr: oracle.clr, edge: browser.version(), operations: oracle.operations.length }, null, 2) + "\n");
    console.log(`Cross-assembly one-word values matched ${oracle.operations.length} Windows x86 results in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
