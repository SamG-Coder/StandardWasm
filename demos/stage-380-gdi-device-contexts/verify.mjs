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

// HBITMAP pixel access for lane D2's GDI+ (decision 0135): live surfaces of 32-bpp bitmaps,
// copies in, undefined for other handles and a named error for other depths.
{
    const gdi = createGdiHost();
    const state = { system: 0 };
    const pixels = Uint32Array.from({ length: 12 }, (_, i) => 0x10203 * (i + 1));
    const bitmap = gdi.createBitmapFromPixels(4, 3, pixels);
    pixels[0] = 0;                                           // the bitmap holds a copy
    const { width, height, surface } = gdi.bitmapPixels(bitmap);
    assert.deepEqual([width, height, surface.read(0, 0, 1, 1)[0]], [4, 3, 0x10203]);
    assert.equal(gdi.registry["gdi32!GetObjectType"](state, bitmap), 7); // OBJ_BITMAP
    const dc = gdi.registry["gdi32!CreateCompatibleDC"](state, 0);
    gdi.registry["gdi32!SelectObject"](state, dc, bitmap);
    assert.equal(gdi.registry["gdi32!GetPixel"](state, dc, 1, 0), 0x060402);      // COLORREF of 0x020406
    assert.equal(gdi.registry["gdi32!SetPixel"](state, dc, 2, 2, 0x0000ff), 0x0000ff);
    assert.equal(gdi.bitmapPixels(bitmap).surface.read(2, 2, 1, 1)[0], 0xff0000); // live while selected
    assert.equal(gdi.bitmapPixels(dc), undefined);
    assert.equal(gdi.bitmapPixels(0x12345678), undefined);
    // 1-bpp bitmaps (decision 0139) answer with their WORD-aligned rows, the 1x1 default bitmap included.
    assert.deepEqual(gdi.bitmapPixels(gdi.registry["gdi32!GetCurrentObject"](state, gdi.registry["gdi32!CreateCompatibleDC"](state, 0), 7)),
        { width: 1, height: 1, bitsPerPixel: 1, rows: new Uint8Array(2) });
    const mask = gdi.createMonochromeBitmap(9, 2, Uint8Array.of(0xa5, 0x80, 0x01, 0x00));
    assert.deepEqual(Array.from(gdi.bitmapPixels(mask).rows), [0xa5, 0x80, 0x01, 0x00]);
    assert.equal(gdi.registry["gdi32!GetObjectType"](state, mask), 7);
    assert.throws(() => gdi.createMonochromeBitmap(9, 2, new Uint8Array(3)), RangeError);
    assert.throws(() => gdi.createBitmapFromPixels(2, 2, new Uint32Array(3)), RangeError);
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
