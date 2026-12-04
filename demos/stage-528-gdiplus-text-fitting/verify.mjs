import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 528 (lane D of #329, decision 0230): GDI+ line fitting with spaces, mono and ClearType (SystemDefault
// drawn first) over memory DCs, compared pixel for pixel between Windows and Edge.
await runGdiPlusStage({
    stage: "stage-528-gdiplus-text-fitting",
    fixture: "Fixture",
    assemblyFile: "FittingFixture.dll",
    extensions: [
        { file: "gdiplus-fonts.mjs", export: "createGdiplusFonts" },
        { file: "gdiplus-text.mjs", export: "createGdiplusText" }
    ],
    assets: ["gdiplus-font-families.json", "gdiplus-advances.json", "gdiplus-glyphs.mjs", "gdiplus-glyphs.json"],
    summary: "line fitting with spaces (excess spread over spaces, then the tail) in mono and ClearType, Segoe UI, Tahoma and " +
        "Microsoft Sans Serif, at fractional origins"
});
