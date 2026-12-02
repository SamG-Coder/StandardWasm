import assert from "node:assert/strict";
import { createGdiHost } from "../stage-74-executable-entry/gdi-host.mjs";
import { createGdiplusHost } from "../stage-74-executable-entry/gdiplus-host.mjs";
import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Host-level checks (decision 0135, lane D's #390 review notes):
// - Documented approximations are reported once per kind through onApproximation.
// - A Graphics on a DC that still holds its 1-bpp default bitmap is created, as on Windows, and
//   drawing on it is the named error.
// - GdipGetDC on the desktop Graphics names the case.
{
    const gdi = createGdiHost();
    const reports = [];
    const plus = createGdiplusHost({ gdi, onApproximation: kind => reports.push(kind) });
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, memory };
    const view = new DataView(memory.buffer);
    const call = (name, ...args) => plus.registry["gdiplus!" + name](state, ...args);
    view.setInt32(16, 1, true);
    assert.equal(call("GdiplusStartup", 8, 16, 0), 0);
    const dc = gdi.registry["gdi32!CreateCompatibleDC"](state, 0);
    const bitmap = gdi.registry["gdi32!CreateBitmap"](state, 8, 8, 1, 32, 0);
    const previous = gdi.registry["gdi32!SelectObject"](state, dc, bitmap);
    assert.equal(call("GdipCreateFromHDC", dc, 32), 0);
    const graphics = view.getUint32(32, true);
    assert.equal(call("GdipCreatePen1", 0xff000000 | 0, 1, 2, 36), 0);
    const pen = view.getUint32(36, true);
    assert.equal(call("GdipSetSmoothingMode", graphics, 4), 0);
    assert.equal(call("GdipDrawLine", graphics, pen, 0, 0, 7, 3), 0);
    assert.equal(call("GdipDrawLine", graphics, pen, 0, 3, 7, 0), 0);
    assert.deepEqual(reports, ["antialiased strokes"]);
    const strict = createGdiplusHost({ gdi, strictApproximations: true });
    const strictCall = (name, ...args) => strict.registry["gdiplus!" + name](state, ...args);
    assert.equal(strictCall("GdiplusStartup", 8, 16, 0), 0);
    assert.equal(strictCall("GdipCreateFromHDC", dc, 52), 0);
    assert.equal(strictCall("GdipCreatePen1", 0xff000000 | 0, 1, 2, 56), 0);
    assert.equal(strictCall("GdipDrawLine", view.getUint32(52, true), view.getUint32(56, true), 0, 0, 7, 3), 0); // aliased: exact
    assert.equal(strictCall("GdipSetSmoothingMode", view.getUint32(52, true), 4), 0);
    assert.throws(() => strictCall("GdipDrawLine", view.getUint32(52, true), view.getUint32(56, true), 0, 0, 7, 3),
        /antialiased strokes is approximate, not Windows-exact, and strictApproximations is set/);
    gdi.registry["gdi32!SelectObject"](state, dc, previous);
    const fresh = gdi.registry["gdi32!CreateCompatibleDC"](state, 0);
    assert.equal(call("GdipCreateFromHDC", fresh, 40), 0);
    assert.throws(() => call("GdipDrawLine", view.getUint32(40, true), pen, 0, 0, 1, 1),
        /gdiplus!GdipDrawLine: drawing on a 1-bpp bitmap is not implemented/);
    assert.equal(call("GdipCreateFromHWND", 0, 44), 0);
    assert.throws(() => call("GdipGetDC", view.getUint32(44, true), 48), /GdipCreateFromHWND\(NULL\) \(the desktop\) has no DC/);
}

// Stage 451 (lane D2 of #329, decision 0135): GDI+ fills, pens, paths, gradients and
// antialiasing, compared between Windows and Edge.
await runGdiPlusStage({
    stage: "stage-451-gdiplus-fills-and-pens",
    fixture: "Fixture",
    assemblyFile: "GdiPlusDrawFixture.dll",
    // Decision 0135's measured tolerances. Every other kernel is bit-exact.
    tolerances: {
        // GDI+ interpolates gradients incrementally: interior pixels are within 2 per channel, and
        // pixels exactly on a tile boundary may take either end color.
        LinearGradients: { delta: 2, outliers: 24 },
        // Thin strokes along flattened Beziers: a few pixels on the other side of a chord.
        ArcStrokes: { delta: 0, outliers: 5 },
        // Antialiased curve edges: within two of the 32 coverage samples.
        AntialiasedEllipse: { delta: 16, outliers: 0 },
        // Antialiased thin and wide strokes: GDI+'s antialiased line rasterizer is not reproduced.
        // The host fills the pen outline with 8x4 coverage instead.
        AntialiasedStrokes: { delta: 71, outliers: 0 }
    },
    browserExpected: {
        DashedLine: "threw Error: StandardWasm gdiplus!GdipDrawLine: dashed pens (DashStyle 1) are not implemented"
    },
    summary: "solid and translucent rectangle, polygon and path fills with GDI's fast path, thin lines in every octant with " +
        "GDI+'s tie rules, polylines, wide pens, linear gradients, arcs and ellipses, 8x4 antialiasing and pen dash state"
});
