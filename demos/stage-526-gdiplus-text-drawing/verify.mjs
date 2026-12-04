import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 526 (lane D of #329, decision 0230): GDI+ DrawString with SingleBitPerPixelGridFit,
// compared pixel for pixel between Windows and Edge. Graphics come from memory DCs only.
await runGdiPlusStage({
    stage: "stage-526-gdiplus-text-drawing",
    fixture: "Fixture",
    assemblyFile: "DrawFixture.dll",
    extensions: [
        { file: "gdiplus-fonts.mjs", export: "createGdiplusFonts" },
        { file: "gdiplus-text.mjs", export: "createGdiplusText" }
    ],
    browserExpected: {
        AntiAliasedText: "threw Error: StandardWasm gdiplus!GdipDrawString: text rendering hint 4 is not implemented (only SingleBitPerPixelGridFit, decision 0230)"
    },
    assets: ["gdiplus-font-families.json", "gdiplus-advances.json", "gdiplus-glyphs.mjs", "gdiplus-glyphs.json"],
    summary: "SingleBitPerPixelGridFit DrawString in Segoe UI (three styles, five sizes), Microsoft Sans Serif and Tahoma, " +
        "GenericTypographic and default layouts at fractional origins, point sizes, colors and clipping"
});
