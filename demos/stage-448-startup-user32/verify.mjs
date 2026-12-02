import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 448 (#329 lane C3): the user32 entries the reference app binds before its first idle that no
// browser host answered (Stage 401): DPI, window text, GetWindow, GetWindowPlacement, the system menu
// and the keyboard layout. The Windows x86 CLR runs the fixture against hidden windows; Edge replays
// every operation against JavaScript windows of the same styles and rectangles, whose procedures pass
// text messages to the host's default text procedure as the oracle's pass them to DefWindowProcW.
// Then Edge checks the documented parts: GetDpiForSystem in an aware process, and a shown frame's
// caption and close box.
const stage = join(root, "demos/stage-448-startup-user32");
const evidence = join(root, "artifacts/stage-448-startup-user32");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "StartupUser32", runtime);
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const compiler = readFileSync(compilerPath);
// The typed native thunks raise CoreLib exceptions, so CoreLib is bundled.
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

async function exercise(compilerBytes, images, oracle, instantiateManagedModule, createWindowState, modules) {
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
    const names = ["StartupError", "SetStartupError", "SystemDpi", "HostingBehavior", "SetHostingBehavior", "MetricForDpi",
        "SetText", "TextLength", "ReadText", "BufferUnit", "RelatedWindow", "ReadPlacement", "PlacementWord", "SystemMenu",
        "EnableItem", "KeyboardLayout", "CurrentThread"];
    const count = tool.CompileBundleDetailed(bundle, manifest(names), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    const imports = WebAssembly.Module.imports(module).map(({ module, name }) => module + "/" + name);
    for (const name of ["GetDpiForSystem", "GetThreadDpiHostingBehavior", "SetThreadDpiHostingBehavior", "GetSystemMetricsForDpi", "SetWindowTextW", "GetWindowTextLengthW", "GetWindowTextW", "GetWindow", "GetWindowPlacement", "GetSystemMenu", "EnableMenuItem", "GetKeyboardLayout"])
        if (!imports.includes("native:USER32.dll/" + name)) throw Error("Expected a typed user32 import for " + name);
    return replay(module, tool, oracle, instantiateManagedModule, createWindowState, modules);

    async function replay(module, tool, oracle, instantiateManagedModule, createWindowState, modules) {
        const { createWindowText, createWindowFrame, processDpiAwareness, sharedWindowSurfaces, windowsSystemColors } = modules;
        const windows = createWindowState();
        const handles = {};
        const log = [];
        // The same caption repaint DefWindowProcW's WM_SETTEXT does in user32-host.mjs.
        const frame = createWindowFrame(windows);
        const texts = createWindowText(windows, (state, hwnd) =>
            frame.paint(state.memory, hwnd, windows.getActiveWindow() === hwnd));
        const name = hwnd => hwnd === 0 ? "zero" : Object.keys(handles).find(key => handles[key] === hwnd) ?? "other";
        const readGuestString = at => {
            const view = new DataView(windows.guestMemory().buffer);
            let text = "";
            for (let offset = at >>> 0, unit; (unit = view.getUint16(offset, true)) !== 0; offset += 2) text += String.fromCharCode(unit);
            return text;
        };
        // The oracle's procedure: DefWindowProcW, logging the three text messages.
        const procedure = self => (msg, wParam, lParam) => {
            const textMessage = msg === 0x0c || msg === 0x0d || msg === 0x0e;
            const sent = msg === 0x0c && lParam !== 0 ? readGuestString(lParam) : null;
            const result = textMessage ? texts.defaultMessage({ memory: windows.guestMemory() }, handles[self], msg, wParam >>> 0, lParam | 0) : 0;
            if (textMessage) log.push({ window: self, msg, wParam: wParam | 0, text: sent, nullText: msg === 0x0c && lParam === 0, result });
            return result;
        };
        const open = (key, style, outer, client, title = "", parent = 0) => {
            handles[key] = windows.register(style, procedure(key), parent ? { parent } : {});
            windows.setWindowGeometry(handles[key], outer, client);
            windows.setWindowTitle(handles[key], title);
        };
        open("A", 0x80000000, [10, 20, 110, 70], [10, 20, 110, 70], "Initial");
        open("F", 0x00CF0000, [30, 40, 330, 240], [38, 71, 322, 232], "Frame");
        open("P", 0x80000000, [50, 60, 250, 160], [50, 60, 250, 160]);
        for (const key of ["C1", "C2", "C3"]) open(key, 0x40000000, [55, 66, 75, 76], [55, 66, 75, 76], "", handles.P);
        const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
        const menus = {};
        const results = [];
        const record = call => {
            guest.SetStartupError(789);
            log.length = 0;
            const result = call();
            return { result, error: guest.StartupError(), messages: log.splice(0) };
        };
        const handle = target => target === "zero" ? 0 : target === "invalid" ? -99 : handles[target];
        for (const op of oracle.operations) {
            const a = op.args;
            switch (op.kind) {
                case "system-dpi": results.push(record(() => guest.SystemDpi())); break;
                case "hosting": results.push(record(() => guest.HostingBehavior())); break;
                case "set-hosting": results.push(record(() => guest.SetHostingBehavior(a.value))); break;
                case "metric": results.push(record(() => guest.MetricForDpi(a.index, a.dpi))); break;
                case "set-text": results.push(record(() => guest.SetText(handle(a.target), a.which))); break;
                case "text-length": results.push(record(() => guest.TextLength(handle(a.target)))); break;
                case "enable-item": {
                    const menu = a.menu === "zero" ? 0 : a.menu === "bad" ? 0x1234 : menus[a.menu];
                    results.push(record(() => guest.EnableItem(menu, a.item, a.flags)));
                    break;
                }
                case "layout": {
                    const thread = a.thread === "zero" ? 0 : a.thread === "current" ? guest.CurrentThread() : 0x7ffffff0;
                    results.push(record(() => guest.KeyboardLayout(thread)));
                    break;
                }
                case "read-text": {
                    const entry = record(() => guest.ReadText(handle(a.target), a.maximum));
                    const count = Math.min(400, Math.max(entry.result + 3, Math.min(Math.max(a.maximum, 0), 400)));
                    results.push({ ...entry, units: Array.from({ length: count }, (_, i) => guest.BufferUnit(i)) });
                    break;
                }
                case "get-window": {
                    guest.SetStartupError(789);
                    const result = name(guest.RelatedWindow(handle(a.target), a.command));
                    results.push({ result, error: guest.StartupError() });
                    break;
                }
                case "placement": {
                    guest.SetStartupError(789);
                    const result = guest.ReadPlacement(handle(a.target), a.length);
                    results.push({ result, error: guest.StartupError(), words: Array.from({ length: 12 }, (_, i) => guest.PlacementWord(i)) });
                    break;
                }
                case "system-menu": {
                    guest.SetStartupError(789);
                    const menu = guest.SystemMenu(handle(a.target), a.revert) >>> 0;
                    const error = guest.StartupError();
                    let result = "zero";
                    if (menu !== 0) {
                        result = Object.keys(menus).find(key => menus[key] === menu) ?? a.name;
                        menus[result] = menu;
                    }
                    results.push({ result, error });
                    break;
                }
                default: throw Error("Unknown operation " + op.kind);
            }
        }

        // Documented checks.
        const checks = {};
        checks.unawareDpi = guest.SystemDpi();
        windows.useDisplayCapabilities({ 88: 144, 90: 144 });
        checks.unawareAt144 = guest.SystemDpi();
        processDpiAwareness(windows).context = -4; // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
        checks.awareAt144 = guest.SystemDpi();
        windows.useDisplayCapabilities(undefined);
        checks.awareWithoutCapabilities = guest.SystemDpi();
        // A shown framed window, active, so its close glyph uses COLOR_CAPTIONTEXT.
        open("V", 0x10CF0000, [400, 100, 700, 300], [408, 131, 692, 292], "V");
        windows.activateTopLevel(handles.V);
        const surface = () => sharedWindowSurfaces(windows).windowSurface(handles.V);
        const pixel = (x, y) => surface().read(x, y, 1, 1)[0] & 0xffffff;
        const darkTitlePixels = () => {
            const block = surface().read(31, 10, 150, 18);
            return block.filter(value => (value & 0xffffff) === windowsSystemColors[9]).length;
        };
        guest.SetText(handles.V, 1);
        const closeX = 300 - 42 + Math.floor((42 - 8) / 2), closeY = 19;
        checks.titleDrawn = darkTitlePixels() > 0;
        const shortTitle = darkTitlePixels();
        guest.SetText(handles.V, 3);
        checks.titleRedrawn = darkTitlePixels() > shortTitle;
        checks.closeBefore = pixel(closeX, closeY);
        const menu = guest.SystemMenu(handles.V, 0);
        guest.EnableItem(menu, 0xf060, 1);
        checks.closeGrayed = pixel(closeX, closeY);
        guest.EnableItem(menu, 0xf060, 0);
        checks.closeEnabled = pixel(closeX, closeY);
        checks.colors = { captionText: windowsSystemColors[9], grayText: windowsSystemColors[17] };
        return { results, checks };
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
        const { createWindowText } = await import("/launch/window-text.mjs");
        const { processDpiAwareness } = await import("/launch/dpi-awareness.mjs");
        const { sharedWindowSurfaces } = await import("/launch/window-surfaces.mjs");
        const { windowsSystemColors } = await import("/launch/gdi-host.mjs");
        const { createWindowFrame } = await import("/launch/window-frame.mjs");
        const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path => {
            const response = await fetch(path);
            if (!response.ok) throw Error(path + " returned HTTP " + response.status);
            return new Uint8Array(await response.arrayBuffer());
        }));
        return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1), oracle, instantiateManagedModule, createWindowState,
            { createWindowText, createWindowFrame, processDpiAwareness, sharedWindowSurfaces, windowsSystemColors });
    }, { source: exercise.toString(), oracle, paths: [...assets.keys()] });
    // The page holds only the launch's windows: where Windows' top-level sibling chain reaches another
    // application's window ("other"), the launch's chain ends (NULL).
    let foreign = 0;
    const expectedFor = operation => {
        if (operation.kind === "get-window" && operation.expected.result === "other") {
            foreign++;
            return { ...operation.expected, result: "zero" };
        }
        return operation.expected;
    };
    for (const [index, operation] of oracle.operations.entries())
        assert.deepEqual(edge.results[index], expectedFor(operation), `Windows parity for operation ${index} (${JSON.stringify({ ...operation, expected: undefined })})`);
    const { checks } = edge;
    assert.deepEqual([checks.unawareDpi, checks.unawareAt144, checks.awareAt144, checks.awareWithoutCapabilities], [96, 96, 144, 96],
        "GetDpiForSystem: 96 while unaware, the display's LOGPIXELSX once aware");
    assert.equal(checks.titleDrawn, true, "SetWindowTextW repaints a shown frame's caption");
    assert.equal(checks.titleRedrawn, true, "a longer title draws more caption text");
    assert.deepEqual([checks.closeBefore, checks.closeGrayed, checks.closeEnabled],
        [checks.colors.captionText, checks.colors.grayText, checks.colors.captionText], "EnableMenuItem(SC_CLOSE) grays and restores the close box");
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({
        compiler: sha256(compiler), fixture: sha256(fixture), clr: oracle.clr, edge: browser.version(),
        operations: oracle.operations.length
    }, null, 2) + "\n");
    console.log(`Startup user32 entries matched ${oracle.operations.length} Windows x86 operations (${foreign} top-level chains end at the launch's own windows), and the documented DPI, caption and close-box checks passed, in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
