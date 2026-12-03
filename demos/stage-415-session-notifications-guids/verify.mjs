import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { createSessionNotificationRegistry } from "../stage-74-executable-entry/wtsapi-host.mjs";
import { createOleRegistry } from "../stage-74-executable-entry/ole-host.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";
import { withLaunchPage } from "../../scripts/launch-page.mjs";

// Stage 415 (#274, lane E of #329, decision 0129): WTSAPI32 session-notification registration and OLE32
// CoCreateGuid. The Windows x86 CLR ran a fixed script on a hidden STATIC window (recorded in
// oracle.json; re-record with STANDARDWASM_RECORD_ORACLE=1). Edge replays it through the Stage 74 launch
// host on a guest window. GUIDs compare by shape (HRESULT, version 4, RFC 4122 variant), never by value.
const stage = join(root, "demos/stage-415-session-notifications-guids");
const evidence = join(root, "artifacts/stage-415-session-notifications-guids");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "SessionGuids", runtime);
assert.equal(oracle.architecture, "X86");
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

// Host-only contract, without compiling: undefined flags are diagnosed; GUIDs are random version 4.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const windows = createWindowState();
    const wts = createSessionNotificationRegistry({ windows });
    assert.throws(() => wts["wtsapi32!WTSRegisterSessionNotification"](state, windows.register(0), 2), /not modelled/);
    const ole = createOleRegistry();
    const seen = new Set();
    for (let i = 0; i < 64; i++) {
        assert.equal(ole["ole32!CoCreateGuid"](state, 64), 0);
        const bytes = new Uint8Array(memory.buffer, 64, 16);
        assert.equal(bytes[7] >> 4, 4);
        assert.equal(bytes[8] >> 6, 2);
        seen.add(Buffer.from(bytes).toString("hex"));
    }
    assert.equal(seen.size, 64);
}

async function exercise(compilerBytes, images, oracle, instantiateManagedModule, createWindowState) {
    const names = ["SavedError", "SetSavedError", "Register", "Unregister", "NewGuidShape", "DistinctAndNull"];
    const { tool, module } = await compileFixtureBundle(compilerBytes, images, names);
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const entry of ["native:WTSAPI32.dll/WTSUnRegisterSessionNotification", "native:OLE32.dll/CoCreateGuid"])
        if (!imports.includes(entry)) throw Error("Expected the typed import " + entry);

    const windows = createWindowState();
    const handles = { w1: windows.register(0), zero: 0 };
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
    const results = [];
    for (const { kind, args } of oracle.operations) {
        guest.SetSavedError(789);
        let value;
        switch (kind) {
            case "unregister": value = guest.Unregister(handles[args[0]]); break;
            case "register": value = guest.Register(handles[args[0]], Number(args[1])); break;
            case "newGuidShape": value = guest.NewGuidShape(); break;
            case "distinctAndNull": value = guest.DistinctAndNull(); break;
            case "destroyWindow": windows.unregister(handles[args[0]]); value = 1; break;
            default: throw Error(kind);
        }
        results.push({ value, error: kind === "unregister" || kind === "register" ? guest.SavedError() : 0 });
    }
    return results;
}

const assets = new Map([["/fixture.dll", fixture], ...companions.map((bytes, i) => ["/companion-" + i + ".dll", bytes])]);
await withLaunchPage(compilerPath, assets, async (page, browser) => {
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
        assert.deepEqual(edge[index], operation.expected,
            `Windows parity for operation ${index} (${operation.kind} ${operation.args.join(",")})`);
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, os: oracle.os, edge: browser.version(),
        operations: oracle.operations.length
    }, null, 2) + "\n");
    console.log(`Session notifications and GUIDs matched ${oracle.operations.length} Windows x86 operations in Edge ${browser.version()}.`);
});
