# Stage 484 · GDI+ image decoding from streams

Run `npm run demo -- stage-484-gdiplus-codecs` on Windows with the .NET 10 SDK, the x86 runtime
and Microsoft Edge, after `npm test`.

Lane D2 of #329, [decision 0146](../../docs/decisions/0146-gdiplus-image-codecs.md). Ordinary C#
kernels pass generated PNG and BMP files through `SHCreateMemStream` to
`GdipCreateBitmapFromStream`, using memory bitmaps only (no window). The x86 CLR is the oracle,
and all 44 kernels must match in Edge.

- **42 decode kernels** (`Images.g.cs`, written from formulas by `Fixture/make-images.mjs`). Each
  records the status, pixel format, size, flags, raw format, resolutions, palette, every
  `GetPixel` value and the `LockBits` bytes in the image's own format. The record comes back as
  the pixels of a 32-bpp bitmap.
  - **PNG:** every color type and bit depth, palettes (short, transparent), `tRNS` color keys,
    Adam7, stored, fixed and dynamic deflate blocks, split `IDAT`, `pHYs` and `gAMA`.
  - **BMP:** 1, 4, 8, 16, 24 and 32 bpp, 565 and 888 bit fields, a V5 alpha mask, top-down rows,
    a core header, RLE8 and RLE4.
- **`MemoryBitmapMetadata`:** the same metadata for `GdipCreateBitmapFromScan0` bitmaps.
- **`DecodedImageOperations`:**
  - Graphics and `SetPixel` on a decoded indexed image
  - `LockBits` of it as 32bppARGB
  - clones
  - `GdipLoadImageFromStream`
  - `DrawImage` of decoded images

Opaque 16-bit gray (`DecodePngGray16`, `DecodePngGray16Wide`) is compared within 1 per channel.
Decision 0146 explains why.
