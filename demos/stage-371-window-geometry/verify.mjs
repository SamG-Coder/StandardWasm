import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root, run } from "../../scripts/toolchain.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 371 (#329 lane C): window geometry and destruction. The Windows x86 CLR runs the fixture
// against a hidden popup with children and a grandchild, recording results, rectangles and every
// message the window procedures receive (each passes it on to the fixture's DefWindowProcW).
// Edge replays the operations on guest windows with the recorded initial geometry.
const stage = join(root, "demos/stage-371-window-geometry");
const evidence = join(root, "artifacts/stage-371-window-geometry");
mkdirSync(evidence, { recursive: true });
const oraclePath = join(evidence, "oracle.json");
const runtime = wasm32Runtime();
run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
runOn32BitClr(runtime, join(stage, "Oracle"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath), fixture = readFileSync(oracle.assembly);
// The typed native thunks raise CoreLib exceptions, so CoreLib is bundled.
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
    const names = ["Left", "Top", "Right", "Bottom", "ReadInt", "SavedError", "SetSavedError", "WindowRect", "ClientRect",
        "SetPosition", "Move", "Destroy", "Parent", "DefaultProcedure"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["SetWindowPos", "MoveWindow", "DestroyWindow", "GetParent", "DefWindowProcW"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    return replay(module, tool, oracle, instantiateManagedModule, createWindowState);

    async function replay(module, tool, oracle, instantiateManagedModule, createWindowState) {
        const windows = createWindowState();
        const log = [];
        const handles = { zero: 0, invalid: -99 };
        const live = ["A", "C", "D", "E", "F"];
        const name = hwnd => hwnd === 0 ? "zero" : live.find(key => handles[key] === hwnd) ?? "unknown";
        let guest;
        const procedure = self => (msg, wParam, lParam) => {
            const hwnd = handles[self];
            const read = (from, count) => Array.from({ length: count }, (_, i) => guest.ReadInt(lParam + 4 * (from + i)));
            const detail = msg === 0x46 || msg === 0x47 ? read(2, 5) : msg === 0x83 ? read(0, 4) :
                msg === 0x210 ? [wParam | 0, name(lParam)] : [wParam | 0, lParam | 0];
            log.push({ window: self, msg, detail });
            return guest.DefaultProcedure(hwnd, msg, wParam, lParam);
        };
        const layout = { A: [0x80000000, {}], C: [0x40000000, { parent: "A", id: 7 }], D: [0x40000000, { parent: "A", id: 8 }],
            E: [0x40000000, { parent: "C", id: 9 }], F: [0x40000000, { parent: "A", id: 10 }] };
        for (const [key, [style, { parent, id }]] of Object.entries(layout)) {
            handles[key] = windows.register(style, procedure(key), parent ? { parent: handles[parent], id } : {});
            const outer = oracle.initial[key].outer;
            windows.setWindowGeometry(handles[key], outer, outer);
        }
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        const rect = () => [guest.Left(), guest.Top(), guest.Right(), guest.Bottom()];
        const results = [];
        for (const op of oracle.operations) {
            const h = handles[op.target];
            guest.SetSavedError(789);
            switch (op.kind) {
                case "query": {
                    const outerResult = guest.WindowRect(h), outer = rect();
                    const clientResult = guest.ClientRect(h);
                    results.push({ outerResult, outer, clientResult, client: rect() });
                    break;
                }
                case "parent": {
                    const parent = name(guest.Parent(h));
                    results.push({ parent, error: guest.SavedError() });
                    break;
                }
                case "set-position": {
                    const result = guest.SetPosition(h, 0, op.x, op.y, op.width, op.height, op.flags);
                    results.push({ result, error: guest.SavedError(), log: log.splice(0) });
                    break;
                }
                case "move": {
                    const result = guest.Move(h, op.x, op.y, op.width, op.height, op.repaint);
                    results.push({ result, error: guest.SavedError(), log: log.splice(0) });
                    break;
                }
                case "destroy": {
                    const result = guest.Destroy(h);
                    results.push({ result, error: guest.SavedError(), log: log.splice(0) });
                    break;
                }
            }
        }
        return results;
    }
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
        assert.deepEqual(edge[index], operation.expected, `Windows parity for operation ${index} (${operation.kind} ${operation.target})`);
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, edge: browser.version(),
        operations: oracle.operations.length
    }, null, 2) + "\n");
    console.log(`Window geometry and destruction matched ${oracle.operations.length} Windows x86 operations in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
