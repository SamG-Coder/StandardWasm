import assert from "node:assert/strict";
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root } from "../../scripts/toolchain.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 444 (#329 lane C3, decision 0128's adapter): the read-only window-manager adapter lane D's
// presenter consumes. Edge loads the launch modules and checks the contract against the window
// state: z-order (newest top-level first; children and message-only windows excluded), windowInfo
// rectangles and visibility, the surface shared with the client DCs, and synchronous change
// notifications with their kinds.
const evidence = join(root, "artifacts/stage-444-window-adapter");
mkdirSync(evidence, { recursive: true });
const compilerPath = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm");

const server = await serveLaunch(0, compilerPath);
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    await page.goto(server.url);
    const result = await page.evaluate(async () => {
        const { createWindowState } = await import("/launch/window-state.mjs");
        const { createWindowManagerAdapter } = await import("/launch/window-adapter.mjs");
        const { sharedWindowSurfaces } = await import("/launch/window-surfaces.mjs");
        const windows = createWindowState();
        const adapter = createWindowManagerAdapter(windows);
        const events = [];
        const unsubscribe = adapter.onTopLevelChange((hwnd, kind) => events.push([hwnd, kind, adapter.topLevelWindows()]));
        const a = windows.register(0x80000000, () => 0);
        windows.setWindowGeometry(a, [0, 0, 100, 50], [0, 0, 100, 50]);
        const b = windows.register(0x90000000, () => 0);
        windows.setWindowGeometry(b, [10, 20, 110, 70], [10, 20, 110, 70]);
        const child = windows.register(0x50000000, () => 0, { parent: b });
        windows.setWindowGeometry(child, [12, 22, 20, 30], [12, 22, 20, 30]);
        windows.register(0, () => 0, { messageOnly: true });
        const created = events.splice(0);
        windows.setWindowGeometry(b, [30, 20, 130, 70], [30, 20, 130, 70]);
        windows.setWindowGeometry(b, [30, 20, 150, 90], [30, 20, 150, 90]);
        windows.setWindowGeometry(b, [0, 0, 10, 10], [0, 0, 10, 10]);
        windows.setWindowGeometry(b, [0, 0, 10, 10], [0, 0, 10, 10]);
        // A client-only change (as after WM_NCCALCSIZE) is reported as a size change.
        windows.setWindowGeometry(b, [0, 0, 10, 10], [1, 2, 9, 9]);
        const changed = events.splice(0);
        const order = adapter.topLevelWindows();
        const info = [adapter.windowInfo(a), adapter.windowInfo(b), adapter.windowInfo(child)];
        // The surface the client DCs draw on is the one the presenter reads.
        const drawn = sharedWindowSurfaces(windows).clientDC(b).surface;
        const sameSurface = adapter.windowSurface(b) === drawn;
        const beforeDraw = adapter.windowSurface(a) === undefined;
        windows.unregister(a);
        const destroyed = events.splice(0);
        unsubscribe();
        windows.unregister(b);
        return { a, b, created, changed, order, info, sameSurface, beforeDraw, destroyed, afterUnsubscribe: events.length,
            gone: adapter.windowInfo(a), finalOrder: adapter.topLevelWindows() };
    });
    const { a, b } = result;
    // Creation: only top-level windows notify, each on top of the order when it is told.
    assert.deepEqual(result.created, [[a, "create", [a]], [b, "create", [b, a]]]);
    // Geometry: a move, a size, both at once, and nothing for an unchanged rectangle.
    assert.deepEqual(result.changed.map(([hwnd, kind]) => [hwnd, kind]), [[b, "move"], [b, "size"], [b, "move"], [b, "size"], [b, "size"]]);
    assert.deepEqual(result.order, [b, a]);
    assert.deepEqual(result.info[0], { visible: false, outer: [0, 0, 100, 50], client: [0, 0, 100, 50] });
    assert.deepEqual(result.info[1], { visible: true, outer: [0, 0, 10, 10], client: [1, 2, 9, 9] });
    assert.equal(result.info[2].visible, true, "a child reports IsWindowVisible");
    assert.ok(result.sameSurface, "windowSurface is the surface the client DCs draw on");
    assert.ok(result.beforeDraw, "no surface before anything draws");
    assert.deepEqual(result.destroyed, [[a, "destroy", [b]]]);
    assert.equal(result.afterUnsubscribe, 0);
    assert.equal(result.gone, undefined);
    assert.deepEqual(result.finalOrder, []);
    writeFileSync(join(evidence, "results.json"), JSON.stringify({ edge: browser.version(), checks: 11 }, null, 2) + "\n");
    console.log(`The window-manager adapter met its contract (z-order, windowInfo, shared surface, change kinds) in Edge ${browser.version()}.`);
} finally {
    await browser.close();
    await server.close();
}
