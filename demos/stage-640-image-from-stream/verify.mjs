import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 640 (#448, #329 lane C2): System.Drawing's own Image.FromStream and new Bitmap(Stream) over a
// MemoryStream, compiled from the unchanged Windows Desktop assemblies. WinForms wraps the stream in its
// COM-callable IStream (ComManagedStream) and GDI+ reads through it; the browser's GDI+ host does so through
// the guest's vtable (decisions 0148 and 0207). Every kernel's size, formats and GetPixel values must match
// the x86 CLR.
//
// The image kernels don't compile yet. Their first stop is recorded below, so the stage fails when it moves:
// update it, or drop it once the kernel runs. The filter kernels (Filters.cs) run and must match.
const firstStop = {
    assembly: "System.Drawing.Common.dll", methodDef: 962, il: 0x53,
    // Lane C3b: the BufferScope<Guid> constructor call at IL 0x42 compiles since Stage 639 (ref struct field receivers).
    reason: "Image.GetAnimatedGifRawData: stloc of the pinned ref Guid from BufferScope<Guid>.GetPinnableReference (`fixed`), pinned locals"
};
const imageKernels = ["ImageFromStreamPngRgba8", "ImageFromStreamPngPalette8", "ImageFromStreamPngGray8", "ImageFromStreamBmp24",
    "BitmapFromStreamPngRgba8", "BitmapFromStreamBmp8"];
await runGdiPlusStage({
    stage: "stage-640-image-from-stream",
    fixture: "Fixture",
    assemblyFile: "ImageFromStreamFixture.dll",
    framework: "net10.0-windows",
    oracle: {
        project: "demos/stage-640-image-from-stream/Oracle",
        dll: "demos/stage-640-image-from-stream/Oracle/bin/Release/net10.0-windows/ImageFromStreamOracle.dll"
    },
    extensions: [{ file: "gdiplus-codecs.mjs", export: "createGdiplusCodecs" }],
    registries: [{ file: "memory-streams.mjs", export: "createMemoryStreams" }],
    assets: ["image-codecs.mjs"],
    expectedStops: Object.fromEntries(imageKernels.map(name => [name, firstStop])),
    summary: "type-test exception filters of 3 and 6 alternatives (the shape on the Image.FromStream path)"
});
