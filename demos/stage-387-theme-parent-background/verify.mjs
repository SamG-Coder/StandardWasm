import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { join } from "node:path";
import { chromium } from "playwright-core";
import { root, run } from "../../scripts/toolchain.mjs";
import { serveLaunch } from "../stage-74-executable-entry/launch-server.mjs";

// Stage 387 (lane D of #329): uxtheme!DrawThemeParentBackground. The Windows oracle (hidden
// windows, never shown) records what the parent receives and the DC state during each message;
// Edge runs the browser host (uxtheme-host.mjs over gdi-host.mjs and lane C3's window state) on
// the same hierarchy and must record the same, scenario for scenario.
const stage = join(root, "demos/stage-387-theme-parent-background");
run("dotnet", ["build", "-c", "Release", join(stage, "Oracle")]);
const oracleRun = spawnSync("dotnet", [join(stage, "Oracle/bin/Release/net10.0/ThemeParentOracle.dll")], { encoding: "utf8", windowsHide: true });
if (oracleRun.status !== 0) throw Error("The Windows oracle failed: " + oracleRun.stderr);
const oracle = JSON.parse(oracleRun.stdout);

// Runs in the page: the same scenarios through the browser host.
async function exercise(childOffset) {
    const { createGdiHost } = await import("/launch/gdi-host.mjs");
    const { createUxThemeHost } = await import("/launch/uxtheme-host.mjs");
    const { createWindowState } = await import("/launch/window-state.mjs");
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, memory };
    const windows = createWindowState();
    const gdi = createGdiHost();
    const ux = createUxThemeHost({ gdi, windows });
    const g = (name, ...args) => gdi.registry["gdi32!" + name](state, ...args);
    const view = () => new DataView(memory.buffer);
    const dc = g("CreateCompatibleDC", 0);
    g("SelectObject", dc, g("CreateBitmap", 120, 80, 1, 32, 0));
    const readState = hdc => {
        g("GetViewportOrgEx", hdc, 64);
        const kind = g("GetClipBox", hdc, 80);
        return [view().getInt32(64, true), view().getInt32(68, true), kind,
            ...[0, 4, 8, 12].map(o => view().getInt32(80 + o, true))];
    };
    const messages = [];
    let eraseReturn = 1, parent, child;
    parent = windows.register(0x00cf0000, (message, wParam, lParam) => {
        if (message === 0x14 || message === 0x318) {
            messages.push({ message, target: "parent", wParamIsDc: (wParam >>> 0) === dc, lParam: lParam | 0, state: readState(wParam) });
            return message === 0x14 ? eraseReturn : 0;
        }
        return 0;
    });
    windows.setWindowGeometry(parent, [100, 100, 400, 300], [108, 131, 392, 292]);
    child = windows.register(0x50000000, () => 0, { parent, id: 7 });
    const childClient = [108 + childOffset[0], 131 + childOffset[1], 108 + childOffset[0] + 80, 131 + childOffset[1] + 40];
    windows.setWindowGeometry(child, childClient, childClient);
    const call = (target, rect) => {
        if (rect) [0, 4, 8, 12].forEach((o, i) => view().setInt32(128 + o, rect[i], true));
        return ux.registry["uxtheme!DrawThemeParentBackground"](state, target, dc, rect ? 128 : 0);
    };
    const runScenario = (name, target, rect, setup) => {
        messages.length = 0;
        g("SetViewportOrgEx", dc, 0, 0, 0);
        g("SelectClipRgn", dc, 0);
        setup?.();
        const result = call(target, rect);
        return { name, result, after: readState(dc), messages: messages.map(m => ({ ...m })) };
    };
    const rect = [5, 6, 50, 30];
    return [
        runScenario("no rectangle", child, null),
        runScenario("rectangle", child, rect),
        runScenario("existing viewport origin", child, null, () => g("SetViewportOrgEx", dc, 3, 4, 0)),
        runScenario("rectangle within an existing clip", child, rect, () => g("IntersectClipRect", dc, 0, 0, 20, 20)),
        runScenario("parent's WM_ERASEBKGND returns 0", child, null, () => { eraseReturn = 0; }),
        runScenario("top-level window", parent, null, () => { eraseReturn = 1; }),
        runScenario("null window", 0, null)
    ];
}

const server = await serveLaunch(0, join(root, "artifacts/StandardWasm.Compiler.wasm"));
const browser = await chromium.launch({ channel: "msedge" });
try {
    const page = await browser.newPage();
    await page.goto(server.url);
    const edge = await page.evaluate(async ({ source, offset }) => (0, eval)("(" + source + ")")(offset),
        { source: exercise.toString(), offset: oracle.childOffset });
    // HRESULTs: the oracle prints them as signed 32-bit integers.
    const normalized = edge.map(scenario => ({ ...scenario, result: scenario.result | 0 }));
    for (const [index, expected] of oracle.scenarios.entries())
        assert.deepEqual(normalized[index], expected, "Windows parity for \"" + expected.name + "\"");
    console.log("Edge " + browser.version() + " matched the Windows oracle for " + oracle.scenarios.length +
        " DrawThemeParentBackground scenarios: WM_ERASEBKGND and WM_PRINTCLIENT to the parent, viewport origin and clip " +
        "during each, the DC restored afterwards, top-level and null windows.");
} finally {
    await browser.close();
    await server.close();
}
