import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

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
