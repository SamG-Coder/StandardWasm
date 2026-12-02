import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 482 (lane D2 of #329, decision 0140): GDI palettes on 32-bpp memory DCs and GDI+'s halftone
// palette, compared between Windows and Edge.
await runGdiPlusStage({
    stage: "stage-482-palettes",
    fixture: "Fixture",
    assemblyFile: "PaletteFixture.dll",
    summary: "DEFAULT_PALETTE's entries, CreatePalette validation, GetPaletteEntries ranges and counts, SetPaletteEntries, " +
        "GetNearestPaletteIndex, SelectPalette/RealizePalette on true-color memory DCs, refused deletion of selected palettes " +
        "and GdipCreateHalftonePalette's 256 entries"
});
