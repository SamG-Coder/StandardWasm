import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 518 (#448 phase 3, #329 lane C2, decision 0207): GDI+ decodes PNG and BMP data from an IStream the
// fixture implements with [UnmanagedCallersOnly] vtable slots, as WinForms' managed stream wrapper is. Windows'
// GDI+ calls the slots it needs; the browser's GDI+ host reads through ISequentialStream::Read (decision 0148's
// dispatchers), and every kernel must match the x86 CLR.
await runGdiPlusStage({
    stage: "stage-518-gdiplus-guest-streams",
    fixture: "Fixture",
    assemblyFile: "GuestStreamFixture.dll",
    framework: "net10.0",
    extensions: [{ file: "gdiplus-codecs.mjs", export: "createGdiplusCodecs" }],
    registries: [{ file: "memory-streams.mjs", export: "createMemoryStreams" }],
    assets: ["image-codecs.mjs"],
    summary: "GdipCreateBitmapFromStream and GdipLoadImageFromStream over a guest IStream ([UnmanagedCallersOnly] vtable): " +
        "PNG and BMP from the start and after a skipped prefix"
});
