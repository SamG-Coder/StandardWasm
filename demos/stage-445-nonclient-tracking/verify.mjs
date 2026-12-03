import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 445 (#329 lane C3, decision 0134): non-client clicks and drags. Edge replays the Windows x86
// oracle (hidden windows: DefWindowProcW's answers to the move/size loop's messages and to the
// non-client button-up/move messages), then drags a shown framed window with real pointer input.
// The loop's order is documented, not recorded (the live loop would take over the owner's cursor).
const stage = join(root, "demos/stage-445-nonclient-tracking");
const evidence = join(root, "artifacts/stage-445-nonclient-tracking");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "FrameTracking", runtime);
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
    const names = ["Slot", "DefaultTracking", "DefaultWithRect", "DefaultWithMinMax", "TakenWord", "PumpOne"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    return { results: await replay(), live: await live() };

    async function replay() {
        const windows = createWindowState();
        const log = [];
        const handles = {};
        const name = hwnd => hwnd === 0 ? "zero" : Object.keys(handles).find(key => handles[key] === hwnd) ?? "other";
        let guest;
        const procedure = self => (msg, wParam, lParam) => {
            log.push({ window: self, msg, detail: [wParam | 0, lParam | 0] });
            if (msg === 0x112 || msg === 0x7b) return 0;
            return guest.DefaultTracking(handles[self], msg, wParam, lParam);
        };
        for (const key of ["F", "G"]) {
            const { style, extendedStyle, outer, client } = oracle.initial[key];
            handles[key] = windows.register(style, procedure(key), { extendedStyle });
            windows.setWindowGeometry(handles[key], outer, client);
        }
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        const slots = count => Array.from({ length: count }, (_, i) => guest.Slot(i));
        return oracle.operations.map(op => {
            const h = handles[op.target];
            if (op.kind === "plain") return { result: guest.DefaultTracking(h, op.msg, op.wParam, op.lParam) | 0, log: log.splice(0) };
            if (op.kind === "rect") {
                const result = guest.DefaultWithRect(h, op.msg, op.wParam, ...op.rect) | 0;
                return { result, rect: slots(4), log: log.splice(0) };
            }
            const result = guest.DefaultWithMinMax(h, op.seed) | 0;
            return { result, info: slots(10), log: log.splice(0) };
        });
    }

    // A shown 300x200 WS_OVERLAPPEDWINDOW at the screen origin, driven by real pointer input.
    async function live() {
        const { attachMouseInput, configureModalLoops } = await import("/launch/mouse-input.mjs");
        const windows = createWindowState();
        const log = [];
        let guest, hwnd;
        // The loop's messages, the clicks that start it and the window's end; flags for WINDOWPOS.
        const watched = new Set([0xa1, 0x112, 0x231, 0x232, 0x24, 0x214, 0x216, 0x46, 0x47, 0x83, 0x85, 0x3, 0x5, 0x215, 0x10, 0x2, 0x82]);
        const flags = lParam => new DataView(windows.guestMemory().buffer).getUint32((lParam >>> 0) + 24, true).toString(16);
        hwnd = windows.register(0x10cf0000, (msg, wParam, lParam) => {
            if (watched.has(msg)) {
                const extra = msg === 0xa1 || msg === 0x214 ? " " + wParam : msg === 0x112 ? " " + (wParam >>> 0).toString(16) :
                    msg === 0x46 || msg === 0x47 ? " " + flags(lParam) : "";
                log.push(msg.toString(16) + extra);
            }
            return guest.DefaultTracking(hwnd, msg, wParam, lParam);
        }, { extendedStyle: 0x100 });
        windows.setWindowGeometry(hwnd, [0, 0, 300, 200], [8, 31, 292, 192]);
        windows.setWindowTitle(hwnd, "Drag");
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        document.body.style.margin = "0";
        const screen = document.createElement("div");
        screen.style.cssText = "position:absolute;left:0;top:0;width:640px;height:480px";
        document.body.append(screen);
        const errors = [];
        attachMouseInput(screen, windows, { onUnsupported: error => errors.push(String(error.message)) });
        globalThis.trackLive = {
            drain() {
                let pumped = 0;
                while (guest.PumpOne() !== 0 && pumped < 1000) pumped++;
                return { log: log.splice(0), errors: errors.splice(0), outer: windows.getWindowGeometry(hwnd)?.outer ?? null,
                    alive: windows.hasWindow(hwnd) };
            },
            // Strict mode on a second window: the loop throws instead of starting.
            strict() {
                configureModalLoops(windows, { strict: true });
                let second;
                second = windows.register(0x10cf0000, (msg, wParam, lParam) => guest.DefaultTracking(second, msg, wParam, lParam), { extendedStyle: 0x100 });
                windows.setWindowGeometry(second, [0, 0, 300, 200], [8, 31, 292, 192]);
                try {
                    guest.DefaultTracking(second, 0x112, 0xf012, 0);
                    return "no error";
                } catch (error) {
                    return String(error.message);
                } finally {
                    configureModalLoops(windows, { strict: false });
                }
            }
        };
        return true;
    }
}

// The documented loop (decision 0134), filtered to the loop's messages. WINDOWPOS entries show
// their flags: activation's z-order check (3), a move (15 then 815 with WM_MOVE) and a size (14
// then 1016 with WM_NCCALCSIZE, WM_NCPAINT and WM_SIZE; Stage 371 adds SWP_NOMOVE and SWP_NOCLIENTMOVE).
const move = ["216", "46 15", "47 815", "3"];
const size = ["214 8", "46 14", "83", "85", "47 1016", "5"];
const steps = [
    ["hover the caption", async page => page.mouse.move(100, 15), [], [0, 0, 300, 200]],
    ["press the caption: activation, then SC_MOVE starts the loop", async page => page.mouse.down(),
        ["a1 2", "46 3", "112 f012", "231"], [0, 0, 300, 200]],
    ["drag", async page => page.mouse.move(125, 40), move, [25, 25, 325, 225]],
    ["drag further", async page => page.mouse.move(150, 65), move, [50, 50, 350, 250]],
    ["release: capture, then WM_EXITSIZEMOVE", async page => page.mouse.up(), ["216", "215", "232"], [50, 50, 350, 250]],
    ["press the bottom-right corner: SC_SIZE | WMSZ_BOTTOMRIGHT", async page => { await page.mouse.move(349, 249); await page.mouse.down(); },
        ["a1 17", "112 f008", "231", "24"], [50, 50, 350, 250]],
    ["size", async page => page.mouse.move(399, 299), size, [50, 50, 400, 300]],
    ["size below the minimum track size (136 x 39)", async page => page.mouse.move(60, 60), size, [50, 50, 186, 89]],
    ["release", async page => page.mouse.up(), ["214 8", "215", "232"], [50, 50, 186, 89]],
    // DestroyWindow hides the shown window first with SWP_HIDEWINDOW (0x97, then 0x1897), as Stage
    // 520 recorded (decision 0166).
    ["click the close box: tracked, then SC_CLOSE, WM_CLOSE, the hide and destruction", async page => {
        await page.mouse.move(160, 65); await page.mouse.down(); await page.mouse.up(); },
        ["a1 20", "215", "112 f060", "10", "46 97", "47 1897", "2", "82"], null]
];

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage({ viewport: { width: 700, height: 500 } });
    const warnings = [];
    page.on("console", message => { if (message.type() === "warning") warnings.push(message.text()); });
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
        assert.deepEqual(edge.results[index], operation.expected, `Windows parity for operation ${index} (${operation.target} 0x${operation.msg?.toString(16) ?? "minmax"})`);

    const live = call => page.evaluate(name => globalThis.trackLive[name](), call);
    for (const [title, act, expected, outer] of steps) {
        await act(page);
        const result = await live("drain");
        assert.deepEqual(result.errors, [], title);
        assert.deepEqual(result.log, expected, title);
        if (outer) assert.deepEqual(result.outer, outer, title + ": window rectangle");
        else assert.equal(result.alive, false, title + ": the window is destroyed");
    }
    const tracking = warnings.filter(text => text.includes("tracking mode"));
    assert.equal(tracking.length, 1, "the tracking-mode deviation is reported once per launch");
    const strict = await live("strict");
    assert.ok(strict.includes("strict mode"), "strict mode throws: " + strict);
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ compiler: sha256(compiler), fixture: sha256(fixture),
        clr: oracle.clr, edge: browser.version(), operations: oracle.operations.length, documentedSteps: steps.length }, null, 2) + "\n");
    console.log(`DefWindowProcW's loop answers matched ${oracle.operations.length} Windows x86 results, and ${steps.length} real ` +
        `drag and click steps followed the documented move/size loop (documented, not recorded), in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
