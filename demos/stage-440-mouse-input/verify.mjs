import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 440 (#329 lane C3, decision 0126): mouse input. Edge replays the Windows x86 oracle
// (recorded once with hidden windows at -32000: capture, TrackMouseEvent, cursors, coordinates,
// mouse metrics and DefWindowProcW's mouse messages), then a second launch receives real pointer
// input through Playwright and is checked against Microsoft's documented input rules.
const stage = join(root, "demos/stage-440-mouse-input");
const evidence = join(root, "artifacts/stage-440-mouse-input");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "MouseInput", runtime);
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

async function exercise(compilerBytes, images, oracle, instantiateManagedModule, createWindowState, systemCursorHandle) {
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
    const names = ["PointX", "PointY", "MouseError", "SetMouseError", "DefaultProcedure", "Capture", "Captured", "Release",
        "ToScreen", "ToClient", "MapPoint", "CursorPosition", "MessagePosition", "Track", "TrackedSize", "TrackedFlags",
        "TrackedWindow", "TrackedHover", "SystemCursor", "ChangeCursor", "CurrentCursor", "Metric", "DoubleClickTime",
        "MouseParameter", "PeekCurrent", "CurrentWindow", "CurrentMessage", "CurrentWParam", "CurrentLParam", "Dispatch"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["SetCapture", "TrackMouseEvent", "LoadCursorW", "MapWindowPoints", "GetSystemMetrics"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    return { results: await replay(), live: await live() };

    async function replay() {
        const windows = createWindowState();
        const log = [];
        const handles = { zero: 0, invalid: -99 };
        const name = hwnd => hwnd === 0 ? "zero" : Object.keys(handles).find(key => key !== "invalid" && handles[key] === hwnd) ??
            "unknown:" + hwnd;
        let guest;
        const procedure = self => (msg, wParam, lParam) => {
            const detail = msg === 0x20 || msg === 0x21 || msg === 0x7b ? [name(wParam | 0), lParam | 0] :
                msg === 0x215 ? [wParam | 0, name(lParam | 0)] : [wParam | 0, lParam | 0];
            log.push({ window: self, msg, detail });
            return guest.DefaultProcedure(handles[self], msg, wParam, lParam);
        };
        const ibeam = systemCursorHandle(32513);
        for (const key of ["A", "C", "D", "F"]) {
            const { outer, client, style, extendedStyle } = oracle.initial[key];
            const child = key === "C" || key === "D";
            handles[key] = windows.register(style, procedure(key), { extendedStyle, parent: child ? handles.A : 0,
                id: key === "C" ? 7 : key === "D" ? 8 : 0, classCursor: child ? ibeam : 0, classStyle: child ? 8 : 0 });
            windows.setWindowGeometry(handles[key], outer, client);
        }
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        const cursorNames = new Map();
        for (const id of [32512, 32513, 32514, 32515, 32516, 32640, 32641, 32642, 32643, 32644, 32645, 32646, 32648,
            32649, 32650, 32651, 32671, 32672]) {
            const handle = guest.SystemCursor(id);
            if (handle !== 0 && !cursorNames.has(handle)) cursorNames.set(handle, "idc-" + id);
        }
        const cursorName = handle => handle === 0 ? "none" : cursorNames.get(handle) ?? "other";
        const takeLog = () => log.splice(0);
        function drain() {
            const posted = [];
            while (guest.PeekCurrent(0, 0, 0, 1) !== 0)
                posted.push({ window: name(guest.CurrentWindow()), msg: guest.CurrentMessage() >>> 0,
                    wParam: guest.CurrentWParam() | 0, lParam: guest.CurrentLParam() | 0 });
            return posted;
        }
        const handle = target => target === null ? 0 : handles[target];
        const results = [];
        let cursorReset = false;
        for (const op of oracle.operations) {
            guest.SetMouseError(789);
            switch (op.kind) {
                case "to-screen": case "to-client": case "map": {
                    const result = op.kind === "to-screen" ? guest.ToScreen(handle(op.target), op.x, op.y) :
                        op.kind === "to-client" ? guest.ToClient(handle(op.target), op.x, op.y) :
                            guest.MapPoint(handle(op.target), handle(op.other), op.x, op.y);
                    results.push({ result, error: guest.MouseError(), x: guest.PointX(), y: guest.PointY() });
                    break;
                }
                case "capture-set": case "capture-release": case "capture-query": {
                    const result = op.kind === "capture-set" ? name(guest.Capture(handle(op.target))) :
                        op.kind === "capture-release" ? String(guest.Release()) : name(guest.Captured());
                    results.push({ result, error: guest.MouseError(), log: takeLog(), posted: drain() });
                    break;
                }
                case "track": {
                    const result = guest.Track(op.size, op.flags, handle(op.target), op.hoverTime);
                    results.push({ result, error: guest.MouseError(), size: guest.TrackedSize() >>> 0,
                        flags: guest.TrackedFlags() >>> 0, window: name(guest.TrackedWindow()), hover: guest.TrackedHover() >>> 0,
                        log: takeLog(), posted: drain() });
                    break;
                }
                case "load-cursor": {
                    const cursor = guest.SystemCursor(op.id);
                    results.push({ cursor: cursorName(cursor), error: guest.MouseError(), repeat: guest.SystemCursor(op.id) === cursor });
                    break;
                }
                case "cursor-set": case "cursor-set-raw": case "cursor-query": {
                    if (!cursorReset) {
                        guest.ChangeCursor(guest.SystemCursor(32512));
                        cursorReset = true;
                        guest.SetMouseError(789);
                    }
                    const result = op.kind === "cursor-set" ? guest.ChangeCursor(op.value === 0 ? 0 : guest.SystemCursor(op.value)) :
                        op.kind === "cursor-set-raw" ? guest.ChangeCursor(op.value) : guest.CurrentCursor();
                    results.push({ result: cursorName(result), error: guest.MouseError() });
                    break;
                }
                case "metric": results.push(guest.Metric(op.index)); break;
                case "double-click-time": results.push(guest.DoubleClickTime() >>> 0); break;
                case "parameter": results.push(guest.MouseParameter(op.action)); break;
                case "default": {
                    const cursor = op.expected.cursor !== null;
                    if (cursor) guest.ChangeCursor(guest.SystemCursor(32514));
                    guest.SetMouseError(789);
                    const wParam = typeof op.wParam === "string" ? handles[op.wParam] : op.wParam;
                    const result = guest.DefaultProcedure(handles[op.target], op.msg, wParam, op.lParam) | 0;
                    results.push({ result, error: guest.MouseError(), log: takeLog(), posted: drain(),
                        cursor: cursor ? cursorName(guest.CurrentCursor()) : null });
                    break;
                }
                default: throw Error("Unknown operation " + op.kind);
            }
        }
        return results;
    }

    // A second launch on a shown 300x200 popup P at the screen origin with three children: B (the
    // I-beam class cursor and CS_DBLCLKS), H (disabled) and T (answers HTTRANSPARENT). A page
    // element stands for the screen; real pointer events reach it through Playwright.
    async function live() {
        const { attachMouseInput } = await import("/launch/mouse-input.mjs");
        const { useIconImages } = await import("/launch/window-cursor.mjs");
        const windows = createWindowState();
        const handles = {};
        const log = [];
        const name = hwnd => Object.keys(handles).find(key => handles[key] === hwnd) ?? String(hwnd);
        let guest;
        const mouseMessages = new Set([0x84, 0x20, 0x21, 0x7b, 0x215, 0x2a1, 0x2a3,
            ...Array.from({ length: 15 }, (_, i) => 0x200 + i)]);
        const word = (msg, value) => msg === 0x20 || msg === 0x21 || msg === 0x7b ? name(value) : value >>> 0;
        const procedure = self => (msg, wParam, lParam) => {
            // A WINDOWPOS address and the other application's thread ID are not stable values.
            const l = msg === 0x46 || msg === 0x47 ? "pos" : msg === 0x1c ? "thread" : lParam | 0;
            log.push(`${self} ${msg.toString(16)} ${word(msg, wParam)} ${l}`);
            if (self === "T" && msg === 0x84) return -1;
            return mouseMessages.has(msg) ? guest.DefaultProcedure(handles[self], msg, wParam, lParam) : 0;
        };
        const ibeam = systemCursorHandle(32513);
        const layout = { P: [0x90000000, [0, 0, 300, 200], {}], B: [0x50000000, [50, 40, 150, 90], { classCursor: ibeam, classStyle: 8 }],
            H: [0x58000000, [200, 20, 260, 60], {}], T: [0x50000000, [160, 100, 220, 150], {}] };
        for (const [key, [style, rect, attributes]] of Object.entries(layout)) {
            handles[key] = windows.register(style, procedure(key), { ...attributes, parent: key === "P" ? 0 : handles.P });
            windows.setWindowGeometry(handles[key], rect, rect);
        }
        ({ exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows));
        document.body.style.margin = "0";
        const screen = document.createElement("div");
        screen.style.cssText = "position:absolute;left:0;top:0;width:300px;height:200px;background:#ddd";
        document.body.append(screen);
        const errors = [];
        attachMouseInput(screen, windows, { onUnsupported: error => errors.push(String(error.message)) });
        globalThis.mouseLive = {
            // Retrieves and dispatches every queued message, as a pump would.
            drain() {
                while (guest.PeekCurrent(0, 0, 0, 1) !== 0) {
                    log.push(`get ${name(guest.CurrentWindow())} ${(guest.CurrentMessage() >>> 0).toString(16)} ` +
                        `${guest.CurrentWParam() >>> 0} ${guest.CurrentLParam() | 0}`);
                    guest.Dispatch();
                }
                return { log: log.splice(0), errors: errors.splice(0), cursor: screen.style.cursor };
            },
            capture: key => name(guest.Capture(key ? handles[key] : 0)),
            release: () => guest.Release(),
            track: (flags, key, hover) => guest.Track(16, flags, handles[key], hover),
            positions() {
                guest.CursorPosition();
                const cursor = [guest.PointX(), guest.PointY()];
                const message = guest.MessagePosition() | 0;
                return { cursor, message: [(message << 16) >> 16, message >> 16] };
            },
            active: () => name(windows.getActiveWindow()),
            // Created cursors (lane D2's iconImage shape): a 2x2 masked cursor with hotspot (1, 0),
            // and one with an inverting pixel, set through the guest's SetCursor.
            createdCursor() {
                const masked = { width: 2, height: 2, pixels: Uint32Array.of(0, 0xff0000, 0x00ff00, 0), mask: Uint8Array.of(1, 0, 0, 1),
                    alpha: false, isIcon: false, hotspot: [1, 0] };
                const inverting = { ...masked, mask: Uint8Array.of(1, 1, 0, 1) };
                useIconImages(windows, handle => handle === 0x2001 ? masked : handle === 0x2002 ? inverting : undefined);
                guest.SetMouseError(789);
                const accepted = guest.ChangeCursor(0x2001), acceptedError = guest.MouseError();
                const css = screen.style.cursor;
                guest.ChangeCursor(0x2002);
                const reported = errors.splice(0);
                guest.SetMouseError(789);
                const rejected = guest.ChangeCursor(0x2003), rejectedError = guest.MouseError();
                guest.ChangeCursor(guest.SystemCursor(32513));
                return { current: guest.CurrentCursor() >>> 0, acceptedError, image: css.startsWith('url("data:image/png;base64,') && css.endsWith('") 1 0, auto'),
                    reported, rejected, rejectedError, accepted: accepted !== 0 };
            }
        };
        return true;
    }
}

const pack = (x, y) => ((x & 0xffff) | (y << 16)) | 0;
const wheelUp = n => ((n << 16) >>> 0);
// What the guest sees for each step, from Microsoft's documented rules (see mouse-input.mjs).
// Entries are "<window> <message> <wParam> <lParam>" for sent and dispatched messages and
// "get ..." for each retrieved one.
const cursorTo = (window, hit, msg) => [`${window} 20 ${window} ${pack(hit, msg)}`, ...(window === "P" ? [] : [`P 20 ${window} ${pack(hit, msg)}`])];
const input = (window, msg, wParam, lParam, { hit = true, cursor = true } = {}) => [
    ...(hit ? [`${window} 84 0 ${hit === true ? lParam : hit}`] : []),
    ...(cursor ? cursorTo(window, 1, msg) : []),
    `get ${window} ${msg.toString(16)} ${wParam} ${lParam}`, `${window} ${msg.toString(16)} ${wParam} ${lParam}`];
const at = (window, x, y, msg, wParam, client) => input(window, msg, wParam, pack(client[0], client[1]),
    { hit: pack(x, y) });
const steps = [
    ["move into B", async page => page.mouse.move(60, 50), at("B", 60, 50, 0x200, 0, [10, 10]), "text"],
    ["press in B (P inactive)", async page => page.mouse.down(), [`B 84 0 ${pack(60, 50)}`,
        // Activation (Stage 441): P is already on top, nothing was active, and it is a click
        // (WA_CLICKACTIVE). P's procedure here passes only mouse messages to DefWindowProcW.
        `B 21 P ${pack(1, 0x201)}`, `P 21 P ${pack(1, 0x201)}`, "P 46 0 pos", "P 1c 1 thread", "P 86 1 0",
        "P 6 2 0", "P 281 1 -1073741809", `P 7 0 0`, ...cursorTo("B", 1, 0x201),
        `get B 201 1 ${pack(10, 10)}`, `B 201 1 ${pack(10, 10)}`], "text"],
    ["release in B", async page => page.mouse.up(), at("B", 60, 50, 0x202, 0, [10, 10]), "text"],
    ["double click in B (CS_DBLCLKS)", async page => page.mouse.dblclick(70, 60), [
        ...at("B", 70, 60, 0x200, 0, [20, 20]), ...at("B", 70, 60, 0x201, 1, [20, 20]), ...at("B", 70, 60, 0x202, 0, [20, 20]),
        ...at("B", 70, 60, 0x203, 1, [20, 20]), ...at("B", 70, 60, 0x202, 0, [20, 20])], "text"],
    // P has no class cursor, so the I-beam stays, as on Windows.
    ["double click in P (no CS_DBLCLKS)", async page => page.mouse.dblclick(20, 150), [
        ...at("P", 20, 150, 0x200, 0, [20, 150]), ...at("P", 20, 150, 0x201, 1, [20, 150]), ...at("P", 20, 150, 0x202, 0, [20, 150]),
        ...at("P", 20, 150, 0x201, 1, [20, 150]), ...at("P", 20, 150, 0x202, 0, [20, 150])], "text"],
    ["right click in B: WM_CONTEXTMENU bubbles", async page => page.mouse.click(60, 50, { button: "right" }), [
        ...at("B", 60, 50, 0x200, 0, [10, 10]), ...at("B", 60, 50, 0x204, 2, [10, 10]),
        `B 84 0 ${pack(60, 50)}`, ...cursorTo("B", 1, 0x205), `get B 205 0 ${pack(10, 10)}`, `B 205 0 ${pack(10, 10)}`,
        `B 7b B ${pack(60, 50)}`, `P 7b B ${pack(60, 50)}`], "text"],
    ["captured move outside B", async (page, live) => { await live("capture", "B"); await page.mouse.move(250, 180); },
        input("B", 0x200, 0, pack(200, 140), { hit: false, cursor: false }), "text"],
    ["release capture", async (page, live) => live("release"), ["B 215 0 0"], "text"],
    ["wheel over B (routing by position)", async page => { await page.mouse.move(60, 50); await page.mouse.wheel(0, 100); }, [
        ...at("B", 60, 50, 0x200, 0, [10, 10]), `B 84 0 ${pack(60, 50)}`,
        `get B 20a ${wheelUp(-120)} ${pack(60, 50)}`, `B 20a ${wheelUp(-120)} ${pack(60, 50)}`, `P 20a ${wheelUp(-120)} ${pack(60, 50)}`], "text"],
    ["disabled child H is skipped", async page => page.mouse.move(220, 30), at("P", 220, 30, 0x200, 0, [220, 30]), "text"],
    ["HTTRANSPARENT child T passes to P", async page => page.mouse.move(170, 110), [`T 84 0 ${pack(170, 110)}`,
        ...at("P", 170, 110, 0x200, 0, [170, 110])], "text"],
    ["moves coalesce", async page => { await page.mouse.move(61, 51); await page.mouse.move(62, 52); },
        at("B", 62, 52, 0x200, 0, [12, 12]), "text"],
    ["TME_LEAVE, then leave B", async (page, live) => { await live("track", 2, "B", 0); await page.mouse.move(20, 150); },
        [`P 84 0 ${pack(20, 150)}`, "get B 2a3 0 0", "B 2a3 0 0", ...cursorTo("P", 1, 0x200),
            `get P 200 0 ${pack(20, 150)}`, `P 200 0 ${pack(20, 150)}`], "text"],
    ["TME_HOVER rests in B", async (page, live) => {
        await page.mouse.move(60, 50);
        await live("drain");
        await live("track", 1, "B", 50);
        await page.waitForTimeout(200);
    }, ["get B 2a1 0 " + pack(10, 10), "B 2a1 0 " + pack(10, 10)], "text"],
    ["TME_LEAVE, then leave the page element", async (page, live) => {
        await live("track", 2, "B", 0);
        await page.mouse.move(400, 300);
    }, ["get B 2a3 0 0", "B 2a3 0 0"], "text"]
];

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage({ viewport: { width: 500, height: 400 } });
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
        const { systemCursorHandle } = await import("/launch/window-cursor.mjs");
        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), oracle, instantiateManagedModule, createWindowState,
            systemCursorHandle);
    }, { source: exercise.toString(), oracle, paths: [...assets.keys()] });
    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], operation.expected,
            `Windows parity for operation ${index} (${operation.kind} ${operation.target ?? operation.id ?? operation.index ?? ""})`);

    const live = (call, ...args) => page.evaluate(({ call, args }) => globalThis.mouseLive[call](...args), { call, args });
    let inputs = 0;
    for (const [title, act, expected, cursor] of steps) {
        await act(page, live);
        const { log, errors, cursor: shown } = await live("drain");
        assert.deepEqual(errors, [], title);
        assert.deepEqual(log, expected, title);
        assert.equal(shown, cursor, title + ": CSS cursor");
        inputs += expected.filter(entry => entry.startsWith("get ")).length;
        if (title === "press in B (P inactive)") assert.equal(await live("active"), "P", "the press activated P");
        if (title === "moves coalesce")
            assert.deepEqual(await live("positions"), { cursor: [62, 52], message: [62, 52] }, "GetCursorPos and GetMessagePos");
    }
    // Created cursors: SetCursor accepts a handle the icon host knows and the page shows its image at
    // the hotspot; an inverting pixel is reported, not drawn as something else; an unknown handle
    // still fails with ERROR_INVALID_CURSOR_HANDLE (1402), as recorded.
    const created = await live("createdCursor");
    assert.equal(created.acceptedError, 0, "SetCursor with a created cursor");
    assert.ok(created.accepted, "the previous cursor is returned");
    assert.ok(created.image, "a created cursor is a CSS image cursor at its hotspot");
    assert.equal(created.reported.length, 1, "an inverting pixel is reported");
    assert.match(created.reported[0], /inverts screen pixels/);
    assert.deepEqual([created.rejected, created.rejectedError], [0, 1402]);
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ compiler: sha256(compiler), fixture: sha256(fixture),
        clr: oracle.clr, edge: browser.version(), operations: oracle.operations.length, steps: steps.length, inputs }, null, 2) + "\n");
    console.log(`Mouse capture, tracking, cursors and coordinates matched ${oracle.operations.length} Windows x86 results, and ` +
        `${steps.length} real pointer sequences produced ${inputs} documented mouse messages, in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
