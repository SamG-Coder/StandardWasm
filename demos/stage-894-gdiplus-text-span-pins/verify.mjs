import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 894 (lane D, #232): System.Drawing.Common's text methods pin a ReadOnlySpan<char> parameter and pass it to a GDI+
// string input (MeasureStringInternal, DrawStringInternal, FontFamily.CreateFontFamily). Decision 0112's read-only pin
// proof now admits those inputs (NativeInputPins). The fixture reproduces the three methods' shapes; every kernel's
// value, pixel hash included, must match the x86 CLR over memory DCs.
await runGdiPlusStage({
    stage: "stage-894-gdiplus-text-span-pins",
    fixture: "Fixture",
    assemblyFile: "SpanPinsFixture.dll",
    framework: "net10.0",
    extensions: [
        { file: "gdiplus-fonts.mjs", export: "createGdiplusFonts" },
        { file: "gdiplus-text.mjs", export: "createGdiplusText" }
    ],
    assets: ["gdiplus-font-families.json", "gdiplus-advances.json", "gdiplus-glyphs.mjs", "gdiplus-glyphs.json"],
    summary: "ReadOnlySpan<char> pins passed to GdipCreateFontFamilyFromName, GdipMeasureString and GdipDrawString"
});
