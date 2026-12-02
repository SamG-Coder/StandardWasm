import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root } from "../../scripts/toolchain.mjs";

// Stage 385, part 1 (lane D of #329, decision 0128): the presenter against a fake window manager
// with the adapter shape proposed to lane C3. A real Worker runs presenter.mjs over CPU surfaces
// and posts scenes and transferred frames; the page shows them with presenter-page.mjs. At 100% and
// 150% device scale, a full-page screenshot (device pixels) must equal the surfaces composited in
// z-order over the white page, pixel for pixel, through restacking, moving, hiding and repainting.
// Part 2, real C# windows through lane C3's adapter, follows once C3 lands it.

const host = join(root, "demos", "stage-74-executable-entry");
const files = {
    "/presenter.mjs": join(host, "presenter.mjs"),
    "/presenter-page.mjs": join(host, "presenter-page.mjs"),
    "/gdi-backend-canvas.mjs": join(host, "gdi-backend-canvas.mjs")
};

// The worker: a fake adapter over three windows and a step function the page drives.
const worker = `
import { createPresenterSource } from "/presenter.mjs";
import { createCpuSurface } from "/gdi-backend-canvas.mjs";
const windows = new Map();
let order = [];
const listeners = [];
const adapter = {
    topLevelWindows: () => order.slice(),
    windowInfo: hwnd => windows.get(hwnd) && { visible: windows.get(hwnd).visible, outer: windows.get(hwnd).outer, client: windows.get(hwnd).client },
    windowSurface: hwnd => windows.get(hwnd)?.surface,
    onTopLevelChange: listener => listeners.push(listener)
};
const presenter = createPresenterSource({ adapter, post: (message, transfer) => self.postMessage(message, transfer) });
const changed = hwnd => listeners.forEach(listener => listener(hwnd, "change"));
function pattern(surface, seed) {
    const pixels = new Uint32Array(surface.width * surface.height);
    for (let y = 0; y < surface.height; y++)
        for (let x = 0; x < surface.width; x++)
            pixels[y * surface.width + x] = ((x * 7 + seed * 50) & 0xff) << 16 | ((y * 5 + seed * 30) & 0xff) << 8 | ((x ^ y) * 3 + seed * 90) & 0xff;
    surface.write(0, 0, surface.width, surface.height, pixels);
}
function create(hwnd, outer, seed, visible) {
    const surface = createCpuSurface(outer[2] - outer[0], outer[3] - outer[1]);
    pattern(surface, seed);
    windows.set(hwnd, { outer, client: [outer[0] + 6, outer[1] + 30, outer[2] - 6, outer[3] - 6], visible, surface });
}
const steps = [
    () => { create(16, [60, 30, 360, 231], 1, true); create(32, [240, 120, 480, 300], 2, true); create(48, [0, 0, 90, 90], 3, false);
            order = [32, 16, 48]; changed(16); },
    () => { order = [16, 32, 48]; changed(16); },                                   // restack
    () => { const w = windows.get(32); w.outer = [300, 150, 540, 330]; w.client = [306, 180, 534, 324]; changed(32); },  // move
    () => { windows.get(16).visible = false; windows.get(48).visible = true; changed(16); },                          // hide, show
    () => { pattern(windows.get(32).surface, 7); presenter.surfaceReleased(windows.get(32).surface); presenter.flush(); }, // repaint
    () => { windows.delete(32); order = [16, 48]; changed(32); }                    // destroy
];
self.onmessage = ({ data }) => { steps[data](); self.postMessage({ stepDone: data, model: [...order].map(hwnd => {
    const w = windows.get(hwnd); return { hwnd, visible: w.visible, outer: w.outer, client: w.client,
        pixels: Array.from(w.surface.read(0, 0, w.surface.width, w.surface.height)) }; }) }); };
`;

async function runAt(browser, scale) {
    const context = await browser.newContext({ viewport: { width: 400, height: 240 }, deviceScaleFactor: scale });
    const page = await context.newPage();
    await page.route("http://127.0.0.1/**", route => {
        const path = new URL(route.request().url()).pathname;
        if (path === "/") return route.fulfill({ contentType: "text/html",
            body: "<!doctype html><style>html,body{margin:0;background:#fff}[data-win32-close]{visibility:hidden}</style><div id=screen style='position:absolute;left:0;top:0;width:400px;height:240px'></div>" });
        if (path === "/worker.mjs") return route.fulfill({ contentType: "text/javascript", body: worker });
        return route.fulfill({ contentType: "text/javascript", body: readFileSync(files[path]) });
    });
    await page.goto("http://127.0.0.1/");
    await page.evaluate(async () => {
        const { createPresenterView } = await import("/presenter-page.mjs");
        const view = createPresenterView(document.getElementById("screen"));
        const worker = new Worker("/worker.mjs", { type: "module" });
        globalThis.step = index => new Promise(resolve => {
            worker.onmessage = ({ data }) => { if (view.handle(data)) return; if (data.stepDone === index) resolve(data.model); };
            worker.postMessage(index);
        });
    });
    const width = 400 * scale, height = 240 * scale;
    for (let index = 0; index < 6; index++) {
        const model = await page.evaluate(index => globalThis.step(index), index);
        await page.evaluate(() => new Promise(requestAnimationFrame));
        // Expected screen: white, then windows bottom-most first.
        const expected = new Uint32Array(width * height).fill(0xffffff);
        for (const window of [...model].reverse()) {
            if (!window.visible) continue;
            const [left, top, right, bottom] = window.outer, w = right - left;
            for (let y = Math.max(0, top); y < Math.min(height, bottom); y++)
                for (let x = Math.max(0, left); x < Math.min(width, right); x++) expected[y * width + x] = window.pixels[(y - top) * w + x - left] & 0xffffff;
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
            return { width: bitmap.width, height: bitmap.height, pixels };
        }, [...png]);
        assert.equal(actual.width, width); assert.equal(actual.height, height);
        let differing = 0, first = null;
        for (let i = 0; i < expected.length; i++)
            if ((actual.pixels[i] >>> 0) !== expected[i]) { differing++; first ??= `(${i % width},${Math.floor(i / width)}) page ${actual.pixels[i].toString(16)} surface ${expected[i].toString(16)}`; }
        assert.equal(differing, 0, `${scale * 100}% step ${index}: ${differing} pixels differ, first ${first}`);
        // decision 0115: each visible window's client element covers its client rectangle in CSS pixels.
        const boxes = await page.evaluate(() => [...document.querySelectorAll("[data-win32-client]")]
            .filter(element => element.parentElement.style.display !== "none")
            .map(element => { const box = element.getBoundingClientRect(); return [Number(element.dataset.win32Client), box.left, box.top, box.right, box.bottom]; }));
        for (const window of model.filter(window => window.visible)) {
            const box = boxes.find(candidate => candidate[0] === window.hwnd);
            assert.ok(box, "no client element for a visible window");
            assert.deepEqual(box.slice(1).map(value => Math.round(value * scale)), window.client, "client box at " + scale);
        }
        assert.equal(boxes.length, model.filter(window => window.visible).length);
    }
    await context.close();
}

const browser = await chromium.launch({ channel: "msedge" });
try {
    for (const scale of [1, 1.5]) await runAt(browser, scale);
    console.log("Edge " + browser.version() + " presented 6 scene steps at 100% and 150% bit for bit: z-order, restacking, " +
        "moving, hiding and showing, a repaint through surfaceReleased/flush, destruction, and decision 0115 client boxes.");
} finally { await browser.close(); }
