import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 485 (lane D2 of #329, decision 0149): GDI+ fonts and font families, compared between
// Windows and Edge. Graphics come from memory DCs only.
await runGdiPlusStage({
    stage: "stage-485-gdiplus-fonts",
    fixture: "Fixture",
    assemblyFile: "FontFixture.dll",
    extensions: [{ file: "gdiplus-fonts.mjs", export: "createGdiplusFonts" }],
    // Windows' answers that depend on fonts or font mapping outside the snapshot (decision 0149).
    browserExpected: {
        MissingFamily: "threw Error: StandardWasm gdiplus!GdipCreateFontFamilyFromName: font family \"Nonexistent Family\" is not in gdiplus-font-families.json",
        LogFontUnknownFace: "threw Error: StandardWasm gdiplus!GdipCreateFontFromLogfontW: the face \"Nonexistent Family\" is not in gdiplus-font-families.json (Windows' font mapper would choose a fallback)",
        LogFontCellHeight: "threw Error: StandardWasm gdiplus!GdipCreateFontFromLogfontW: lfHeight 12 (GDI's cell-height font mapping) is not implemented"
    },
    assets: ["gdiplus-font-families.json"],
    summary: "font families by name, substitutes and generics, design metrics per style, GdipCreateFont in every unit, " +
        "size and style, font heights through Graphics and given a DPI, GdipGetLogFontW and GdipCreateFontFromLogfontW"
});
