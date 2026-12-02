import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 385, part 2 (lane D of #329, decision 0128): the presenter over real windows. Two visible
// popups live in the launch's window state (lane C3, #408) and are presented through
// resource-host.mjs with platform.present. A C# guest (Stage 420's PaintGuest: BeginPaint,
// FillRect, EndPaint) paints them; frames reach the page only through the GDI host's EndPaint
// hook. After each step (paint, restack by activation, move, repaint, destroy) a full-page Edge
// screenshot must equal the windows' surfaces composited in z-order, pixel for pixel, at 100% and
// 150% device scale. No desktop UI is involved.
const runtime = wasm32Runtime();
const { fixture } = recordedOracle(join(root, "demos/stage-420-window-device-contexts"), "WindowDeviceContexts", runtime);
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");
const companions = ["System.Private.CoreLib", "System.Runtime", "System.Runtime.InteropServices", "netstandard"]
    .map(name => readFileSync(join(runtime.directory, name + ".dll")));

// Runs in the page: compiles the fixture, then exposes step(i) -> the model to compare against.
async function prepare(compilerBytes, images) {
    const { instantiateManagedModule } = await import("/launch/resource-host.mjs");
    const { createWindowState } = await import("/launch/window-state.mjs");
    const { createWindowManagerAdapter } = await import("/launch/window-adapter.mjs");
    const { createPresenterView } = await import("/launch/presenter-page.mjs");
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
    const names = ["InvalidateArea", "PaintPass"];
    const parts = names.map(name => {
        const bytes = encoder.encode(name), record = new Uint8Array(8 + bytes.length);
        new DataView(record.buffer).setUint32(0, tool.FindRow(source, upload(encoder.encode(name))), true);
        new DataView(record.buffer).setUint32(4, bytes.length, true);
        record.set(bytes, 8);
        return record;
    });
    const manifest = new Uint8Array(parts.reduce((size, part) => size + part.length, 0));
    let at = 0;
    for (const part of parts) { manifest.set(part, at); at += part.length; }
    const capacity = 1 << 22;
    const output = tool.CreateBytes(capacity), diagnostic = tool.CreateDiagnostic();
    const count = tool.CompileBundleDetailed(bundle, upload(manifest), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count);
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));

    const windows = createWindowState();
    const popup = 0x90000000; // WS_POPUP | WS_VISIBLE: the window rectangle is the client
    const a = windows.register(popup, () => 0);
    windows.setWindowGeometry(a, [0, 0, 0, 0], [0, 0, 0, 0]);
    windows.setWindowGeometry(a, [30, 30, 180, 120], [30, 30, 180, 120]);
    const b = windows.register(popup, () => 0);
    windows.setWindowGeometry(b, [0, 0, 0, 0], [0, 0, 0, 0]);
    windows.setWindowGeometry(b, [120, 60, 270, 150], [120, 60, 270, 150]);
    const view = createPresenterView(document.getElementById("screen"));
    const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows, undefined,
        { present: message => view.handle(message) });
    const adapter = createWindowManagerAdapter(windows);
    // A full repaint with one COLOR_* + 1 brush, then a partial one with another.
    const paint = (hwnd, whole, part) => {
        guest.InvalidateArea(hwnd, 0, 0, 1000, 1000, 1);
        guest.PaintPass(hwnd, 1, 1, whole);
        guest.InvalidateArea(hwnd, 12, 18, 60, 42, 1);
        guest.PaintPass(hwnd, 13, 19, part);
    };
    const steps = [
        () => { paint(a, 14, 2); paint(b, 3, 6); },                 // paint both (b on top: created last)
        () => windows.activateTopLevel(a),                         // restack: a on top
        () => windows.setWindowGeometry(b, [24, 90, 174, 180], [24, 90, 174, 180]),   // move b
        () => paint(b, 7, 24),                                     // repaint b
        () => windows.unregister(b)                                // destroy b (inactive; destroying the active
                                                                   // window while another could take activation
                                                                   // is a named host limit, lane C3)
    ];
    globalThis.step = index => {
        steps[index]();
        return adapter.topLevelWindows().map(hwnd => {
            const info = adapter.windowInfo(hwnd), surface = adapter.windowSurface(hwnd);
            return { hwnd, visible: info.visible, outer: info.outer,
                pixels: surface ? Array.from(surface.read(0, 0, surface.width, surface.height)) : null };
        });
    };
    return steps.length;
}

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    for (const scale of [1, 1.5]) {
        const context = await browser.newContext({ viewport: { width: 300, height: 200 }, deviceScaleFactor: scale });
        const page = await context.newPage();
        const images = [fixture, ...companions];
        const assets = new Map(images.map((bytes, i) => ["/image-" + i + ".dll", bytes]));
        await page.route("**/*.dll", route => {
            const bytes = assets.get(new URL(route.request().url()).pathname);
            return bytes ? route.fulfill({ body: bytes, contentType: "application/octet-stream" }) : route.continue();
        });
        await page.goto(server.url);
        await page.evaluate(() => {
            document.body.innerHTML = "<div id=screen style='position:absolute;left:0;top:0;width:300px;height:200px'></div>";
            document.body.style.cssText = "margin:0;background:#fff";
            document.head.insertAdjacentHTML("beforeend", "<style>[data-win32-close]{visibility:hidden}</style>");
        });
        const steps = await page.evaluate(async ({ source, paths }) => {
            const fetched = await Promise.all(["/StandardWasm.Compiler.wasm", ...paths].map(async path =>
                new Uint8Array(await (await fetch(path)).arrayBuffer())));
            return (0, eval)("(" + source + ")")(fetched[0], fetched.slice(1));
        }, { source: prepare.toString(), paths: [...assets.keys()] });
        const width = 300 * scale, height = 200 * scale;
        for (let index = 0; index < steps; index++) {
            const model = await page.evaluate(index => globalThis.step(index), index);
            await page.evaluate(() => new Promise(requestAnimationFrame));
            const expected = new Uint32Array(width * height).fill(0xffffff);
            for (const window of [...model].reverse()) {
                if (!window.visible || !window.pixels) continue;
                const [left, top, right, bottom] = window.outer, w = right - left;
                for (let y = Math.max(0, top); y < Math.min(height, bottom); y++)
                    for (let x = Math.max(0, left); x < Math.min(width, right); x++)
                        expected[y * width + x] = window.pixels[(y - top) * w + x - left] & 0xffffff;
            }
            const png = await page.screenshot({ type: "png" });
            const actual = await page.evaluate(async bytes => {
                const bitmap = await createImageBitmap(new Blob([new Uint8Array(bytes)], { type: "image/png" }));
                const canvas = new OffscreenCanvas(bitmap.width, bitmap.height);
                const context = canvas.getContext("2d");
                context.drawImage(bitmap, 0, 0);
                const data = context.getImageData(0, 0, bitmap.width, bitmap.height).data;
                const pixels = [];
                for (let i = 0; i < data.length; i += 4) pixels.push(data[i] << 16 | data[i + 1] << 8 | data[i + 2]);
                return pixels;
            }, [...png]);
            let differing = 0, first = null;
            for (let i = 0; i < expected.length; i++)
                if ((actual[i] >>> 0) !== expected[i]) { differing++; first ??= `(${i % width},${Math.floor(i / width)}) page ${actual[i].toString(16)} surface ${expected[i].toString(16)}`; }
            assert.equal(differing, 0, `${scale * 100}% step ${index}: ${differing} pixels differ, first ${first}`);
            // The painted windows really were painted (not a page of untouched surfaces).
            if (index === 0) assert.ok(model.every(window => window.pixels?.some(pixel => (pixel & 0xffffff) !== 0)), "both windows painted");
        }
        await context.close();
    }
    console.log("Edge " + browser.version() + " presented C#-painted windows bit for bit at 100% and 150%: EndPaint frames, " +
        "restacking by activation, a move, a repaint and destruction, through resource-host's presenter and lane C3's adapter.");
} finally {
    await browser.close();
    await server.close();
}
