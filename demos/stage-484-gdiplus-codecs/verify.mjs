import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 484 (lane D2 of #329, decision 0146): GDI+ decodes generated PNG and BMP files from
// SHCreateMemStream streams, compared between Windows and Edge. Kernels use memory bitmaps only.
// Each kernel's record (status, metadata, palette, GetPixel values, LockBits bytes) comes back
// as the pixels of a 32-bpp bitmap.
await runGdiPlusStage({
    stage: "stage-484-gdiplus-codecs",
    fixture: "Fixture",
    assemblyFile: "CodecFixture.dll",
    // Opaque 16-bit gray PNGs: within 1 per channel of Windows (decision 0146).
    tolerances: {
        DecodePngGray16: { delta: 1, outliers: 0 },
        DecodePngGray16Wide: { delta: 1, outliers: 0 }
    },
    extensions: [{ file: "gdiplus-codecs.mjs", export: "createGdiplusCodecs" }],
    registries: [{ file: "memory-streams.mjs", export: "createMemoryStreams" }],
    assets: ["image-codecs.mjs"],
    summary: "GdipCreateBitmapFromStream over SHCreateMemStream for PNG (every color type and depth, palettes, tRNS, " +
        "Adam7, stored/fixed/dynamic deflate, pHYs, gAMA) and BMP (1-32 bpp, bitfields, V5 alpha, top-down, core headers, " +
        "RLE): pixel formats, flags, raw formats, resolutions, palettes, GetPixel and LockBits bytes"
});
