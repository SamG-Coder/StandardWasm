import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 527 (lane D of #329, decision 0230): GDI+ ClearType text (ClearTypeGridFit and SystemDefault
// drawn first) over memory DCs, compared pixel for pixel between Windows and Edge.
await runGdiPlusStage({
    stage: "stage-527-gdiplus-cleartype-text",
    fixture: "Fixture",
    assemblyFile: "ClearTypeFixture.dll",
    extensions: [
        { file: "gdiplus-fonts.mjs", export: "createGdiplusFonts" },
        { file: "gdiplus-text.mjs", export: "createGdiplusText" }
    ],
    assets: ["gdiplus-font-families.json", "gdiplus-advances.json", "gdiplus-glyphs.mjs", "gdiplus-glyphs.json"],
    summary: "ClearType DrawString (ClearTypeGridFit and SystemDefault) in Segoe UI, Microsoft Sans Serif and Tahoma, " +
        "GDI+'s blend table over colored backgrounds, both layouts, point sizes and clipping"
});
