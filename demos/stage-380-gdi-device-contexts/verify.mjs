import assert from "node:assert/strict";
import { createGdiHost } from "../stage-74-executable-entry/gdi-host.mjs";
import { createCpuSurface } from "../stage-74-executable-entry/gdi-backend-canvas.mjs";
import { runGdiStage } from "./gdi-stage.mjs";

// The decision 0116 window-DC handoff that lane C's GetDC/BeginPaint use: a DC drawing into a
// shared window surface at a client origin, clipped to the visible region lane C supplies.
{
    const gdi = createGdiHost();
    const surface = createCpuSurface(8, 6);
    const hdc = gdi.acquireWindowDC({ surface, origin: [2, 1], visible: [[0, 0, 4, 3], [0, 3, 2, 4]] });
    const state = { system: 0 };
    assert.equal(gdi.registry["gdi32!GetObjectType"](state, hdc), 3); // OBJ_DC, not OBJ_MEMDC
    assert.equal(gdi.fillRectWithBrush(hdc, [-5, -5, 50, 50], 6), 1); // COLOR_WINDOW + 1
    const filled = Array.from(surface.read(0, 0, 8, 6), (pixel, i) => pixel ? 1 : 0).join("");
    assert.equal(filled, "00000000" + "00111100" + "00111100" + "00111100" + "00110000" + "00000000");
    assert.equal(gdi.registry["gdi32!SelectObject"](state, hdc, gdi.registry["gdi32!CreateBitmap"](state, 1, 1, 1, 32, 0)), 0);
    assert.equal(gdi.releaseWindowDC(hdc), 1);
    assert.equal(gdi.releaseWindowDC(hdc), 0);
}


// Stage 380 (issue #330, lane D of #329, decision 0116): the GDI device context model and object
// lifetime, compared between the x86 CLR on Windows and the browser host in Edge.
await runGdiStage({
    stage: "stage-380-gdi-device-contexts",
    fixture: "Fixture",
    assemblyFile: "GdiContextFixture.dll",
    // The host leaves gdi32!Ellipse unimplemented: EntryPointNotFoundException (-9), not
    // DllNotFoundException (-8), because the registry knows gdi32.
    browserExpected: { UnimplementedEntry: "-9" },
    summary: "memory DCs, stock and created objects, deferred deletion, SaveDC/RestoreDC, origins, regions, clipping, " +
        "fonts, device caps, stale handles and a located EntryPointNotFoundException for gdi32!Ellipse"
});
