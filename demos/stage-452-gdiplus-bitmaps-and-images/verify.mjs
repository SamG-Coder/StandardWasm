import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 452 (lane D2 of #329, decision 0135): GDI+ bitmaps, pixel formats, LockBits, image
// drawing and the HBITMAP round trip, compared between Windows and Edge.
await runGdiPlusStage({
    stage: "stage-452-gdiplus-bitmaps-and-images",
    fixture: "Fixture",
    assemblyFile: "GdiPlusImageFixture.dll",
    browserExpected: {
        DrawImageHighQualityBicubic: "threw Error: StandardWasm gdiplus!GdipDrawImageRect: scaled or fractional drawing with " +
            "InterpolationMode 7 (prefiltered Bicubic/HighQuality) is not implemented"
    },
    summary: "bitmap formats and metadata, premultiply/unpremultiply conversions, caller scan0, LockBits in every format pair, " +
        "drawing into bitmaps and their DCs, unscaled, nearest-neighbor and bilinear DrawImage, the HBITMAP round trip, RotateFlip, ImageAttributes " +
        "color matrices, keys, remaps and wrap modes, texture brushes and property items"
});
