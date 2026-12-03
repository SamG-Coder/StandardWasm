# Stage 518 · GDI+ over guest IStreams

Run `npm run demo -- stage-518-gdiplus-guest-streams` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is [decision 0207](../../docs/decisions/0207-gdiplus-guest-streams.md), lane C2 of #329 (#448 phase 3). `Image.FromStream` gives GDI+ an `IStream` the program implements. This stage builds one the same way, as a native object whose vtable holds `[UnmanagedCallersOnly]` stdcall statics, over PNG and BMP bytes. It passes the stream to `GdipCreateBitmapFromStream` and `GdipLoadImageFromStream`.

On Windows the real GDI+ calls the slots it needs. A scratch trace recorded the order: `Seek(0, CUR)`, `Stat`, a sniffing `Read`, then `Seek(0, SET)` and reads from offset 0. In Edge, the GDI+ host follows that order through the decision 0148 dispatchers. Every kernel must match the x86 CLR:
- **`PngFromGuestStream`, `BmpFromGuestStream`, `PngImageFromGuestStream`:** status, size, pixel format and every `GetPixel` value.
- **`BmpThroughLongSeek`:** the same, with `Seek` declared as CsWin32 does (`long dlibMove`). Decision 0148's dispatcher recombines the two stack words into the `long`.
- **`BmpAfterSkippedPrefix`:** the stream starts at offset 3, after a 3-byte prefix. GDI+ picks the BMP codec at the current position but decodes from offset 0, so Windows returns `InvalidParameter`, and so does the host.

The stage uses lane D's GDI+ runner (Stage 450), which now accepts a net10.0 fixture and binds guest callbacks for every kernel.
