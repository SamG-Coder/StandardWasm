import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 525 (lane D of #329, decision 0205): GDI+ string formats and MeasureString, compared
// between Windows and Edge. Graphics come from memory DCs only; nothing is shown on screen.
await runGdiPlusStage({
    stage: "stage-525-gdiplus-text-measurement",
    fixture: "Fixture",
    assemblyFile: "TextFixture.dll",
    extensions: [
        { file: "gdiplus-fonts.mjs", export: "createGdiplusFonts" },
        { file: "gdiplus-text.mjs", export: "createGdiplusText" }
    ],
    browserExpected: {
        DrawText: "threw Error: StandardWasm gdiplus!GdipDrawString: text rendering hint 0 is not implemented (only SingleBitPerPixelGridFit, decision 0230)"
    },
    assets: ["gdiplus-font-families.json", "gdiplus-advances.json", "gdiplus-glyphs.mjs", "gdiplus-glyphs.json"],
    summary: "string formats (created, generic, cloned, their settings), GenericTypographic and default-format " +
        "MeasureString over six faces in four styles at several sizes and every hint, font units, layout rectangles and alignment, " +
        "lengths and null arguments"
});
