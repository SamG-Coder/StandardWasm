# 0146 · GDI+ image decoding from streams

Status: proposed by lane D2 of #329 (Claude). It builds on decision 0135 (the GDI+ flat API) and
its images part. Lane D keeps GDI+ text (Stages 453–454), as agreed on #329.

## Problem

System.Drawing loads images through `GdipCreateBitmapFromStream` and `GdipLoadImageFromStream`.
`new Bitmap(stream)` and `Image.FromStream` call them, and so do resources and image lists.
GDI+ then reads an IStream and decodes the file with Windows' codecs. The browser host had no
decoder, and nothing that could stand in for an IStream.

## Decision

- **`image-codecs.mjs`** is a pure decoder from bytes to `{ width, height, format, stride,
  pixels, palette, flags, rawFormat, dpi }`.
  - It decodes PNG and BMP into the pixel format, palette and metadata that Windows 11's GDI+
    reports.
  - It inflates deflate data synchronously, because the browser's `DecompressionStream` is
    asynchronous.
- **`gdiplus-codecs.mjs`** is a GDI+ host extension with the four stream entries:
  `GdipCreateBitmapFromStream`, `GdipLoadImageFromStream`, and their ICM variants.
  - The ICM variants decode identically: no color profile is applied, and files with
    color-management chunks are a named error.
  - They build the bitmap through `context.createDecodedBitmap`, which `gdiplus-images.mjs`
    provides.
- **`memory-streams.mjs`** implements `shlwapi!SHCreateMemStream`. It copies the guest bytes and
  returns an IStream pointer in guest memory, which GDI+ entries resolve with `memoryStream()`.
  - The vtable has no callable slots. A guest call through it fails in the decision 0086 COM
    dispatcher as an unregistered receiver.
  - A stream the guest implements, such as .NET's managed IStream wrapper behind
    `Image.FromStream`, is a named error until the host can call guest code (lane C2's helper,
    #360).
- **Decoded images in `gdiplus-images.mjs`:**
  - A bitmap carries `decoded = { format, flags, rawFormat, dpi, palette, native, modified }`.
  - 24bppRGB, 32bppRGB and 32bppARGB results keep their pixels in that format.
  - An indexed result (1, 4 or 8 bpp) keeps a 32bppARGB working copy for every read, write and
    drawing, plus the file's index bytes for `LockBits` in the indexed format.
  - `GdipGetImagePixelFormat`, `Flags`, `RawFormat`, `Horizontal/VerticalResolution` and
    `Palette(Size)` report the decoded values.
  - Memory bitmaps report 96 dpi, the MemoryBMP raw format and an empty palette.
- **Wiring:** `resource-host.mjs` adds the memory-stream registry and the codecs extension. The
  GDI+ stage runner gains a `registries` option for registries of other DLLs.

## Measured rules (Windows 11 x86, Stage 484)

**PNG pixel formats:**
- Palette images with 1, 4 or 8 bits and no `tRNS` → 1/4/8bppIndexed. The palette is the
  `PLTE`, opaque and unpadded.
- 1-bit gray → 1bppIndexed with a black and white palette.
- 8-bit RGB → 24bppRGB.
- Everything else → 32bppARGB. That includes 2-bit palettes, palettes with `tRNS`, gray of 2–16
  bits, gray with alpha, 16-bit RGB and RGBA, and color-keyed images.

**PNG values:**
- 16-bit samples keep their high byte, except opaque 16-bit gray (see Tolerance).
- Gray of 2 and 4 bits scales to 0–255.
- A pixel matching the `tRNS` key becomes transparent black, 0x00000000.
- A palette index past the `PLTE` reads as opaque black, both in an indexed image and in the
  32bppARGB result.
- `gAMA` is ignored.

**BMP pixel formats:**
- 1, 4 and 8 bpp → indexed, with the color table as an opaque palette of its `biClrUsed` length.
- 24 bpp → 24bppRGB, top-down or bottom-up.
- 32 bpp `BI_RGB` → 32bppRGB, keeping the stored fourth byte.
- 16 bpp (555, or 565 bit fields) → 32bppRGB. The fields widen by repeating their high bits, and
  the fourth byte is 0xFF.
- Bit fields with an alpha mask (V5 header) → 32bppARGB.
- RLE8 and RLE4 → 32bppRGB with a 0 fourth byte; pixels the runs skip stay 0.
- `BITMAPCOREHEADER` files are read with 3-byte color entries.

**Flags:**
- ReadOnly (0x10000) and HasRealPixelSize (0x2000) always.
- HasRealDpi (0x1000) when the file states a resolution: a PNG `pHYs` in meters, or any BMP info
  header.
- HasAlpha (0x2) for every 32bppARGB result.
- ColorSpaceGray (0x40) for gray PNGs without alpha or a key; ColorSpaceRGB (0x10) otherwise.

**Metadata:**
- Resolution is pixels per meter × 0.0254 as a float, so 3780 reads as 96.012 dpi; 96 when the
  file states none.
- Raw format: `ImageFormatPNG` (b96b3caf-…) or `ImageFormatBMP` (b96b3cab-…).

**Decoded images:**
- `GdipGetImageGraphicsContext` succeeds on a decoded indexed image.
- `SetPixel` stores any color and `GetPixel` returns it.
- A clone keeps the decoded format, flags, raw format, resolution and palette.
- LockBits pads rows to 4 bytes, and Windows leaves the padding bytes uninitialized.

## Tolerance

Opaque 16-bit gray PNGs go through a WIC converter whose rounding thresholds move up to about 0.2
of a step from v / 257. The result depends only on the value, is monotonic and is not positional
(Stage 484 `PngGray16Wide`, 2,048 samples). The host rounds v / 257, which is within 1 of Windows
on every channel and matches 96% of samples. This is the only approximation. It is reported
through the decision 0135 approximation reporter, and `strictApproximations` makes it an error.

## Named errors

- GIF, JPEG, TIFF, ICO and metafiles
- PNG `cHRM`, `sRGB` and `iCCP` (color management), and unknown critical chunks
- BMP bit-field widths other than 5, 6 and 8, and compressions other than RLE4, RLE8 and bit fields
- Any malformed file (a truncated stream, bad deflate data, a bad header)
- Streams the host did not create
- Writing locks, user-buffer locks or modified-image locks in an indexed format
- Rotating decoded indexed images

## Follow-ups

- `GdipCreateBitmapFromFile` and `GdipLoadImageFromFile` over the Win32 file system.
- Encoders: `GdipSaveImageToStream` and `GdipSaveImageToFile`.
- GIF and ICO.
- Managed streams, once lane C2's callback helper lands.
