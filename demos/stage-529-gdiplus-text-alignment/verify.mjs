import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 529 (lane D of #329, decision 0230): GDI+ DrawString in layout rectangles with alignment, mono and ClearType (SystemDefault
// drawn first) over memory DCs, compared pixel for pixel between Windows and Edge.
await runGdiPlusStage({
    stage: "stage-529-gdiplus-text-alignment",
    fixture: "Fixture",
    assemblyFile: "AlignmentFixture.dll",
    extensions: [
        { file: "gdiplus-fonts.mjs", export: "createGdiplusFonts" },
        { file: "gdiplus-text.mjs", export: "createGdiplusText" }
    ],
    assets: ["gdiplus-font-families.json", "gdiplus-advances.json", "gdiplus-glyphs.mjs", "gdiplus-glyphs.json"],
    summary: "DrawString in fractional layout rectangles with near, center and far alignment in both directions, " +
        "mono and ClearType, GenericTypographic and default layouts, Segoe UI at 11, 12 and 16 px"
});
