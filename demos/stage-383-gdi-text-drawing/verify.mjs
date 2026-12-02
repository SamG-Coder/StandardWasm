import { runGdiStage } from "../stage-380-gdi-device-contexts/gdi-stage.mjs";

// Stage 383 (lane D of #329, decision 0117): GDI text drawing. TextOutW, ExtTextOutW and
// DrawTextW/DrawTextExW pixels, return values, rectangles and modified strings are compared bit for
// bit with Windows; glyph coverage and blending come from the Windows glyph snapshot.
await runGdiStage({
    stage: "stage-383-gdi-text-drawing",
    fixture: "Fixture",
    assemblyFile: "GdiTextDrawingFixture.dll",
    summary: "ClearType, antialiased and one-bit text in Segoe UI, Microsoft Sans Serif and Tahoma, OPAQUE cells, " +
        "text alignment and TA_UPDATECP, ExtTextOutW options and advances, clipping, DrawTextW placement, " +
        "DT_CALCRECT, word breaks, ellipses, prefixes, tabs, DrawTextExW margins, underline and strike-out"
});
