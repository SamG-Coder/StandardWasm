import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 410 (#329 lane C, decision 0116 handoff): USER32 window DCs are lane D's GDI DCs. The
// Windows x86 oracle (recorded; a hidden popup and its hidden child, never shown) fixes the hidden
// case: InvalidateRect succeeds but the window stays clean, the paint DC and GetDC report
// NULLREGION, FillRect succeeds without drawing, GetPixel returns CLR_INVALID, a released DC stops
// working, and GetDC(NULL) is a SIMPLEREGION screen DC. Edge replays it, then checks the visible
// case on a host-only visible window against the documented semantics.
const stage = join(root, "demos/stage-410-window-device-contexts");
const evidence = join(root, "artifacts/stage-410-window-device-contexts");
mkdirSync(evidence, { recursive: true });
const runtime = wasm32Runtime();
const { oracle, fixture } = recordedOracle(stage, "WindowDeviceContexts", runtime);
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
    const count = tool.CompileBundleDetailed(bundle, manifest(["BoxLeft", "BoxTop", "BoxRight", "BoxBottom", "PaintErase", "PaintLeft",
        "PaintTop", "PaintRight", "PaintBottom", "Get", "Release", "ClipBox", "PaintPass", "FillResult", "Pixel",
        "InvalidateArea"]), output, diagnostic);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));

    const results = await replay(module, tool, oracle, instantiateManagedModule, createWindowState);
    return { results, visible: await visibleCase(module, tool, instantiateManagedModule, createWindowState) };

    // A visible popup exists only in the host: its paint DC is clipped to the update area.
    async function visibleCase(module, tool, instantiate, createWindows) {
        const windows = createWindows();
        const hwnd = windows.register(0x90000000, () => 0);
        windows.setWindowGeometry(hwnd, [10, 20, 110, 70], [10, 20, 110, 70]);
        const { exports: guest } = await instantiate(module, tool, [], {}, "Fixture.exe", windows);
        const box = () => [guest.BoxLeft(), guest.BoxTop(), guest.BoxRight(), guest.BoxBottom()];
        const pass = (x, y) => {
            const invalidated = guest.InvalidateArea(hwnd, 5, 6, 30, 20, 1);
            guest.PaintPass(hwnd, x, y, 6);
            return { invalidated, box: box(), erase: guest.PaintErase(),
                rcPaint: [guest.PaintLeft(), guest.PaintTop(), guest.PaintRight(), guest.PaintBottom()],
                fill: guest.FillResult(), pixel: guest.Pixel() >>> 0 };
        };
        const inside = pass(10, 10), outside = pass(40, 40);
        const hdc = guest.Get(hwnd);
        const clip = guest.ClipBox(hdc), client = box();
        return { inside, outside, client: { clip, box: client, released: guest.Release(hwnd, hdc) } };
    }

    async function replay(module, tool, oracle, instantiateManagedModule, createWindowState) {
        const windows = createWindowState();
        const handles = { zero: 0, invalid: -99 };
        // The oracle's geometry: popup A at (10,20) 100x50, child C at (3,4) 20x10 in A's client.
        handles.A = windows.register(0x80000000, () => 0);
        windows.setWindowGeometry(handles.A, [10, 20, 110, 70], [10, 20, 110, 70]);
        handles.C = windows.register(0x40000000, () => 0, { parent: handles.A, id: 7 });
        windows.setWindowGeometry(handles.C, [13, 24, 33, 34], [13, 24, 33, 34]);
        const { exports: guest } = await instantiateManagedModule(module, tool, [], {}, "Fixture.exe", windows);
        const box = () => [guest.BoxLeft(), guest.BoxTop(), guest.BoxRight(), guest.BoxBottom()];
        return oracle.operations.map(op => {
            const hwnd = handles[op.target];
            if (op.kind === "paint") {
                const invalidated = guest.InvalidateArea(hwnd, 5, 6, 30, 20, 1);
                const hdc = guest.PaintPass(hwnd, 10, 10, 6) !== 0;
                return { invalidated, hdc, box: box(), erase: guest.PaintErase(),
                    rcPaint: [guest.PaintLeft(), guest.PaintTop(), guest.PaintRight(), guest.PaintBottom()],
                    fill: guest.FillResult(), pixel: guest.Pixel() >>> 0 };
            }
            const hdc = guest.Get(hwnd);
            if (hdc === 0) return { hdc: false };
            const clip = guest.ClipBox(hdc);
            const b = box();
            const released = guest.Release(hwnd, hdc), again = guest.Release(hwnd, hdc), after = guest.ClipBox(hdc);
            return { hdc: true, clip, box: op.target === "zero" ? [b[0], b[1], b[2] > 0 ? 1 : 0, b[3] > 0 ? 1 : 0] : b,
                released, again, after };
        });
    }
}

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
        assert.deepEqual(edge.results[index], operation.expected, `Windows parity for ${operation.kind} ${operation.target}`);
    // Documented visible-window behavior: the paint DC's clip is the update area, a fill with
    // COLOR_WINDOW + 1 (white) lands inside it, GetPixel outside the clip is CLR_INVALID, and
    // fErase stays set when WM_ERASEBKGND returns 0. GetDC covers the whole client.
    const painted = { invalidated: 1, box: [5, 6, 30, 20], erase: 1, rcPaint: [5, 6, 30, 20], fill: 1 };
    assert.deepEqual(edge.visible.inside, { ...painted, pixel: 0x00ffffff });
    assert.deepEqual(edge.visible.outside, { ...painted, pixel: 0xffffffff });
    assert.deepEqual(edge.visible.client, { clip: 2, box: [0, 0, 100, 50], released: 1 });
    const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ compiler: sha256(compiler), fixture: sha256(fixture),
        clr: oracle.clr, edge: browser.version(), operations: oracle.operations.length, visible: edge.visible }, null, 2) + "\n");
    console.log(`Window device contexts matched ${oracle.operations.length} Windows x86 results and the visible-window ` +
        `clip checks in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
