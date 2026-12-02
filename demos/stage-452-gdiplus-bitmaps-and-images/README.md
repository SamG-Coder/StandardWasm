# Stage 452 · GDI+ bitmaps, pixel formats, LockBits and DrawImage

Run `npm run demo -- stage-452-gdiplus-bitmaps-and-images` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test`.

Lane D2 of #329, item 4, part 1 ([decision 0135, images addendum](../../docs/decisions/0135-gdiplus-flat-api.md)).
An ordinary C# library P/Invokes the GDI+ flat API. Bitmaps live in memory, and drawing goes only into
memory bitmaps and memory DCs, so no window opens. The x86 CLR on real GDI+ is the oracle. Edge
runs the same kernels against `gdiplus-images.mjs` through the GDI+ host, and all 20 must match bit
for bit.

- 32bppARGB, 32bppPARGB, 32bppRGB and 24bppRGB bitmaps: format, flags, type, raw format and frame
  GUIDs, frame count, and invalid sizes and formats
- GetPixel/SetPixel across alphas and values, and LockBits views of every format pair (the
  premultiply and unpremultiply rounding)
- Caller-owned scan0 memory that the bitmap reads and writes in place, and stride validation
- LockBits: a premultiplied view of a region, WrongState while locked, Win32Error for a second
  unlock, write-only conversion, ImageLockModeUserInputBuf, and out-of-range rectangles
- Drawing into bitmaps of each format: blending, opaque fills, and a clipped translucent Clear
- GdipGetDC on a bitmap Graphics: the sentinel DIB and the opaque write-back of GDI's changes,
  for ARGB and 24bppRGB
- Unscaled DrawImage from every format onto an HDC: clipped, translated and partly off-canvas
- Scaled DrawImage with NearestNeighbor and Bilinear: 2×, 3×, ½×, 1.5× and source rectangles,
  plus a fractional position
- HighQualityBicubic must fail in the browser with the named host error
- GdipCreateBitmapFromHBITMAP and GdipCreateHBITMAPFromBitmap with background colors
- RotateFlip in all eight types, and CloneImage
- ImageAttributes color matrices, including ControlPaint's disabled-image matrix, SkipGrays and
  invalid arguments
- Color keys and remap tables, how they order with the matrix, and Bitmap-type settings
  overriding Default
- Wrap modes in bilinear and nearest-neighbor DrawImage, including the raw clamp color
- Texture brushes in every wrap mode, with translated transforms, pens and invalid wraps
- Property items on memory bitmaps
- Texture brushes under 2x, 1.5x by 0.75x and 3x by 2x transforms, which stay bilinear even in
  NearestNeighbor mode
- Texture brushes under mirroring transforms: -1, -2 by -1.5 and 1.5 by -1
