import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 442 (#329 lane C3, decision 0132): ShowWindow and visibility. Edge replays the Windows x86
// oracle (recorded once with off-screen tool windows and non-activating commands: SW_HIDE,
// SW_SHOWNA, SW_SHOWNOACTIVATE, child shows and SetWindowPos show/hide, with every message), then
// checks the documented activating SW_SHOW on a shown window, which is invalidated for painting.
const stage = join(root, "demos/stage-442-show-window");
const evidence = join(root, "artifacts/stage-442-show-window");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "ShowVisibility", runtime);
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
    const names = ["ShowError", "SetShowError", "ReadShowWord", "DefaultShow", "Show", "Visible", "Minimized", "Maximized",
        "Active", "Place", "TakeOne", "TakenWindow", "TakenMessage", "TakenWParam", "TakenLParam"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["ShowWindow", "IsWindowVisible", "SetWindowPos", "IsIconic", "IsZoomed"])
        if (!imports.includes("native:USER32.dll/" + name) && !imports.some(entry => entry.toLowerCase().endsWith("/" + name.toLowerCase())))
            throw Error("Expected an import for " + name);
    return { results: await replay(), live: await live() };

    function namer(handles) {
        return hwnd => {
            hwnd |= 0;
            if (hwnd === 0) return "zero";
            return Object.keys(handles).find(name => handles[name] === hwnd) ?? (hwnd > -100 && hwnd < 100 ? "hwnd:" + hwnd : "other");
        };
    }

    async function replay() {
        const windows = createWindowState();
        const log = [];
        const handles = {};
        const name = namer(handles);
        let guest;
        const procedure = self => (msg, wParam, lParam) => {
            const word = offset => guest.ReadShowWord(lParam + offset);
            const detail = msg === 0x06 ? [wParam | 0, name(lParam)] : msg === 0x07 || msg === 0x08 ? [name(wParam), lParam | 0] :
                msg === 0x1c ? [wParam | 0, lParam === 0 ? "zero" : "thread"] : msg === 0x86 ? [wParam | 0, lParam === 0 ? "zero" : "handle"] :
                msg === 0x46 || msg === 0x47 ? [name(word(0)), name(word(4)), word(8), word(12), word(16), word(20), word(24)] :
                msg === 0x83 && wParam !== 0 ? [0, 4, 8, 12].map(word) : [wParam | 0, lParam | 0];
            log.push({ window: self, msg, detail });
            return guest.DefaultShow(handles[self], msg, wParam, lParam);
        };
        const parents = { C: "A", E: "F" };
        for (const key of ["A", "C", "F", "E"]) {
            const { style, extendedStyle, outer, client } = oracle.initial[key];
            handles[key] = windows.register(style, procedure(key), { extendedStyle, parent: parents[key] ? handles[parents[key]] : 0,
                // The overlapped window has not had WM_SIZE and WM_MOVE yet; popups and children got them at creation.
                sizeMoveSent: key !== "F" });
            windows.setWindowGeometry(handles[key], outer, client);
        }
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        const handle = target => target === "zero" ? 0 : target === "invalid" ? -99 : handles[target];
        function drain() {
            const posted = [];
            while (guest.TakeOne() !== 0)
                posted.push({ window: name(guest.TakenWindow()), msg: guest.TakenMessage() >>> 0,
                    wParam: guest.TakenWParam() | 0, lParam: guest.TakenLParam() | 0 });
            return posted;
        }
        const state = () => ({ visible: ["A", "C", "F", "E"].map(key => guest.Visible(handles[key])), active: name(guest.Active()) });
        const results = [];
        for (const op of oracle.operations) {
            guest.SetShowError(789);
            if (op.kind === "show") {
                const result = guest.Show(handle(op.target), op.command);
                const error = guest.ShowError();
                results.push({ result, error, log: log.splice(0), posted: drain(), state: state() });
            } else if (op.kind === "place") {
                const result = guest.Place(handle(op.target), 0, 0, 0, 0, 0, op.flags);
                const error = guest.ShowError();
                results.push({ result, error, log: log.splice(0), posted: drain(), state: state() });
            } else if (op.kind === "default") {
                const result = guest.DefaultShow(handles[op.target], op.msg, op.wParam, op.lParam) | 0;
                results.push({ result, error: guest.ShowError(), log: log.splice(0), posted: drain(), state: state() });
            } else throw Error("Unknown operation " + op.kind);
        }
        return results;
    }

    // The documented activating show, on the screen: a hidden 300x200 popup P at the origin, in a
    // launch whose paint state (window-paint.mjs) schedules WM_PAINT.
    async function live() {
        const { createWindowPaint } = await import("/launch/window-paint.mjs");
        const { createThreadMessageQueue } = await import("/launch/window-messages.mjs");
        const { createWindowManagerAdapter } = await import("/launch/window-adapter.mjs");
        const windows = createWindowState();
        const handles = {};
        const log = [];
        const name = namer(handles);
        let guest;
        const procedure = self => (msg, wParam, lParam) => {
            const w = msg === 0x07 || msg === 0x08 ? name(wParam) : wParam | 0;
            const l = msg === 0x06 ? name(lParam) : msg === 0x1c ? "thread" : msg === 0x86 ? (lParam === 0 ? "zero" : "handle") :
                msg === 0x46 || msg === 0x47 ? "flags:" + guest.ReadShowWord(lParam + 24) : lParam | 0;
            log.push(`${self} ${msg.toString(16)} ${w} ${l}`);
            // P is registered without a window class, so it has no class brush to erase with; the
            // procedure answers WM_ERASEBKGND itself.
            if (msg === 0x14) return 1;
            return guest.DefaultShow(handles[self], msg, wParam, lParam);
        };
        handles.P = windows.register(0x80000000, procedure("P"), {});
        windows.setWindowGeometry(handles.P, [0, 0, 300, 200], [0, 0, 300, 200]);
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        // The presenter's view (Stage 444's adapter): what it is told, and whether P is visible to it.
        const adapter = createWindowManagerAdapter(windows);
        const notified = [];
        adapter.onTopLevelChange((hwnd, kind) => notified.push(`${name(hwnd)} ${kind}`));
        const scratch = new WebAssembly.Memory({ initial: 1 });
        const paint = createWindowPaint(scratch, windows, { getDC: () => 0, releaseDC: () => 0 }, () => {});
        createThreadMessageQueue(scratch, windows, () => {}, paint.nextPaint);
        globalThis.showLive = {
            show: (key, command) => guest.Show(handles[key], command),
            // Retrieves queued messages; WM_PAINT stays until validated, so it ends the drain.
            drain() {
                while (guest.TakeOne() !== 0) {
                    const message = guest.TakenMessage() >>> 0;
                    log.push(`get ${name(guest.TakenWindow())} ${message.toString(16)}`);
                    if (message === 0x0f) break;
                }
                return { log: log.splice(0), visible: guest.Visible(handles.P), active: name(guest.Active()),
                    notified: notified.splice(0), presented: adapter.windowInfo(handles.P).visible };
            }
        };
        return true;
    }
}

// SW_SHOWNA moves a top-level window to the top without SWP_NOZORDER. On Windows the insert-after
// HWND then names the window that stays above it and SWP_NOZORDER in WM_WINDOWPOSCHANGED says
// whether it moved, both of which depend on other applications' windows. The replay compares
// those two values as "above" and without that bit, for both sides; every other value as recorded.
const showNa = 0x53;
const normalize = expected => !expected.log ? expected : { ...expected, log: expected.log.map(entry =>
    (entry.msg === 0x46 || entry.msg === 0x47) && (entry.detail[6] & 0xff & ~4) === showNa
        ? { ...entry, detail: entry.detail.map((value, index) => index === 1 ? "above" : index === 6 ? value & ~4 : value) } : entry) };

const flags = value => "flags:" + value;
const liveSteps = [
    ["SW_SHOW on a hidden top-level window activates it (documented)", 5, 0, [
        "P 18 1 0", `P 46 0 ${flags(0x43)}`, `P 46 0 ${flags(0x03)}`, "P 1c 1 thread", "P 86 1 zero", "P 6 1 zero",
        "P 281 1 -1073741809", "P 282 2 0", "P 7 zero 0", "P 85 1 0",
        // Stage 520 (decision 0166) recorded the erase before WM_WINDOWPOSCHANGED.
        "P 14 0 0", `P 47 0 ${flags(0x1847)}`, "get P f"], { visible: 1, active: "P", notified: ["P show"], presented: true }],
    ["SW_SHOW again does nothing", 5, 24, ["get P f"], { visible: 1, active: "P", notified: [], presented: true }]
];

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    const images = [fixture, ...companions];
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
        assert.deepEqual(normalize(edge.results[index]), normalize(operation.expected),
            `Windows parity for operation ${index} (${operation.kind} ${operation.target} ${operation.command ?? operation.flags ?? operation.msg})`);
    const live = (call, ...args) => page.evaluate(({ call, args }) => globalThis.showLive[call](...args), { call, args });
    for (const [title, command, result, expected, state] of liveSteps) {
        assert.equal(await live("show", "P", command), result, title + ": result");
        const { log, ...now } = await live("drain");
        assert.deepEqual(log, expected, title);
        assert.deepEqual(now, state, title + ": state");
    }
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ compiler: sha256(compiler), fixture: sha256(fixture),
        clr: oracle.clr, edge: browser.version(), operations: oracle.operations.length, documented: liveSteps.length }, null, 2) + "\n");
    console.log(`ShowWindow and visibility matched ${oracle.operations.length} Windows x86 results, and ${liveSteps.length} ` +
        `documented activating shows on the screen behaved as specified, in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
