import { runGdiStage } from "../stage-380-gdi-device-contexts/gdi-stage.mjs";

// Stage 381 (issue #330, lane D of #329, decision 0112): GDI fills, raster operations, blits,
// rectangles, cosmetic lines and pixels, compared bit for bit between Windows and Edge.
await runGdiStage({
    stage: "stage-381-gdi-fills-and-blits",
    fixture: "Fixture",
    assemblyFile: "GdiFillFixture.dll",
    summary: "FillRect, PatBlt and BitBlt raster operations, overlapping and clipped blits, integer StretchBlt, " +
        "Rectangle with ROP2, cosmetic lines in every octant, Polyline joins, FrameRect, pixels, complex clips and DC colors"
});
