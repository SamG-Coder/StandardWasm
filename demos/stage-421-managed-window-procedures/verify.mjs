import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 421 (#360, decision 0127): managed window procedures. The Windows x86 CLR runs the fixture's
// own exports against real user32 on message-only windows and records every result and the
// procedures' message log (oracle.json). Edge compiles the same DLL, where
// Marshal.GetFunctionPointerForDelegate<WNDPROC> returns a host-retained token, and replays the
// operations through the Stage 74 host.
const stage = join(root, "demos/stage-421-managed-window-procedures");
const evidence = join(root, "artifacts/stage-421-managed-window-procedures");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const operationsPath = join(stage, "operations.json");
const { oracle, fixture } = recordedOracle(stage, "WindowProcedures", runtime, [operationsPath]);
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

async function exercise(compilerBytes, images, operations, instantiateManagedModule, createWindowState) {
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
            const view = new DataView(record.buffer);
            view.setUint32(0, row(name), true);
            view.setUint32(4, bytes.length, true);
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
    const names = ["Register", "SamePointer", "DistinctPointer", "NullDelegate", "ClassInfoProcedure", "Create", "Send",
        "Post", "PumpOne", "Subclass", "Unsubclass", "LogCount", "LogField", "ClearLog"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    // Without CoreLib's own conversion there is no retain import: the token must come from the lowering.
    const retain = "standardwasm:callbacks/retain:i32(i32,i32,i32,i32)";
    if (!imports.includes(retain)) throw Error("Expected the WNDPROC retain import, got " + imports.join(", "));
    // Located diagnostics: a delegate whose Invoke takes a string, and the untyped Delegate overload.
    const rejected = ["RejectTextDelegate", "RejectUntyped"].map(entry => ({
        entry, status: tool.CompileBundleDetailed(bundle, manifest([entry]), output, diagnostic), location: location()
    }));

    const windows = createWindowState();
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
    const results = [];
    for (const { call, args } of operations) {
        if (call === "log") {
            const entries = [];
            for (let i = 0; i < guest.LogCount(); i++) entries.push([0, 1, 2, 3, 4].map(field => guest.LogField(i, field)));
            guest.ClearLog();
            results.push(entries);
        } else results.push(guest[call](...args) | 0);
    }
    // An exception escaping a managed window procedure: the CLR fail-fasts, Edge traps. Last, since a
    // trap leaves the instance's managed state undefined.
    let escaped;
    try {
        guest.Send(1, 0x8009, 0, 0);
        escaped = "returned";
    } catch (error) {
        escaped = error instanceof WebAssembly.RuntimeError ? "trap" : String(error);
    }
    return { results, rejected, escaped, imports: imports.filter(name => name.startsWith("standardwasm:callbacks/")) };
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
    const edge = await page.evaluate(async ({ source, operations, paths }) => {
        const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
        const { createWindowState } = await import("/launch/window-state.mjs");
        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), operations, instantiateManagedModule, createWindowState);
    }, { source: exercise.toString(), operations: oracle.operations.map(({ call, args }) => ({ call, args })), paths: [...assets.keys()] });

    writeFileSync(join(evidence, "edge-results.json"), JSON.stringify(edge, null, 1) + "\n");
    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], operation.expected, `Windows parity for operation ${index} (${operation.call})`);
    const [text, untyped] = edge.rejected;
    assert.equal(text.status, -2, "a delegate with a string parameter is diagnosed");
    assert.equal(text.location[0], 1, "the diagnostic names CoreLib's GetFunctionPointerForDelegate<TDelegate>");
    assert.equal(untyped.status, -2, "the untyped Delegate overload is diagnosed");
    assert.equal(untyped.location[0], 1, "the untyped diagnostic is located in CoreLib");
    assert.equal(edge.escaped, "trap", "an exception escaping a window procedure ends the launch");
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, os: oracle.os, edge: browser.version(),
        operations: oracle.operations.length, callbackImports: edge.imports, rejected: edge.rejected
    }, null, 2) + "\n");
    console.log(`Managed window procedures matched ${oracle.operations.length} Windows x86 operations in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
