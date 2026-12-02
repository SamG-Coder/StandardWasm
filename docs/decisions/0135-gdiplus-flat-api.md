# 0135 · The GDI+ flat API over the GDI host

Status: proposed by lane D2 of #329 (Claude). Builds on decision 0116 (the GDI host and its
replaceable backend).

## Problem

System.Drawing.Common and WinForms reach 139 `gdiplus.dll` entries in the Stage 117 census, and
`Graphics`, `Font`, `Image` and `Region` construction makes about 1,300 reached methods depend
on them ([ranking](../../demos/stage-450-gdiplus-graphics-state/entry-ranking.md)). For the
unchanged executable to draw what it draws on Windows, the browser needs GDI+'s semantics:
- status codes
- object lifetime
- graphics state
- transforms and regions
- the pixels of its fills and pens

## Decision

### Modules

| Module (`demos/stage-74-executable-entry/`) | Owns |
| --- | --- |
| `gdiplus-host.mjs` | The decision 0083 registry (`gdiplus!Gdip*`), handles, graphics state, matrices, regions, paths, brushes, pens and status codes |
| `gdiplus-raster.mjs` | Geometry and pixels: Bezier flattening, coverage masks, thin lines, wide-pen outlines and compositing, with every measured rule documented in its header |

- **Extensions:** `createGdiplusHost({ gdi, windowDC, extensions })` accepts extension modules.
  Each one receives the host context and returns more entries. The context holds the handle table,
  the `NotInitialized` and `ObjectBusy` wrappers, guest memory, `deviceMatrix`, shading and the
  composite pipeline. An extension can't redefine an entry. Lane D's GDI+ text (fonts, families,
  StringFormat, DrawString and MeasureString, agreed on #329, Stages 453–454) plugs in this way
  from its own `gdiplus-text.mjs`. Images stay with lane D2 (Stage 452).
- `resource-host.mjs` registers the host with one line next to lane D's GDI host.
- `gdi-assets.mjs` serves both modules.
- `gdi-host.mjs` gains one export, `drawingTarget(hdc)`. It returns the DC's backend surface, the
  DC origin on that surface, the visible clip in DC device coordinates and the logical-to-device
  offset. GDI+ draws onto that surface through the decision 0116 backend interface (`read` and
  `write`), so a WebGPU backend (#313) still replaces only the backend.

### Graphics over a DC

`GdipCreateFromHDC` snapshots the DC's drawing target. Windows does the same: viewport-origin and
clip changes made after creation don't affect the Graphics (Stage 450, `DeviceContextHandoff`).
- `GdipGetDC` hands back the same HDC and marks the Graphics busy, so other calls return
  `ObjectBusy` until `GdipReleaseDC`.
- `GdipCreateFromHWND(NULL)` gives a desktop Graphics. Its transforms, DPI and state work, but
  drawing on it is a named host error.
- Other HWNDs need a `windowDC` hook from lane C. Until that hook exists they are a named host
  error.

### Status codes and lifetime (measured, Stage 450)

- **Before startup:** every entry returns `GdiplusNotInitialized` (18) until `GdiplusStartup`, and
  again after the last balanced `GdiplusShutdown`.
- **Startup:**
  - Versions 1–3 are accepted. Anything else is `UnsupportedGdiplusVersion`.
  - `SuppressBackgroundThread` without an output pointer is `InvalidParameter`. With one, the hook
    pointers can't exist in the browser, so it's a named host error.
- **Bad handles:** a null handle or null out pointer is `InvalidParameter`.
- **Units:** `GdipCreatePen1` rejects `UnitDisplay`. `GdipSetPageUnit` rejects `UnitWorld`.
- **Values Windows accepts as given:** `GdipCreatePath` accepts any fill-mode value, and only 1
  fills by winding. Dash style values from Custom (5) up keep the custom array. `GdipSetPenMode`
  accepts all five alignments.
- **`GdipCreateLineBrushFromRect`:**
  - `WrapModeClamp` is `InvalidParameter`.
  - A bad mode or an empty rectangle is `OutOfMemory`.
- **Modes read back normalized:**
  - Smoothing Default and HighSpeed read back as None (3), HighQuality as AntiAlias (4).
  - Interpolation starts as Bilinear (3). Default and Low read back as Bilinear, High as
    HighQualityBicubic.
- **Restoring state:** `GdipRestoreGraphics` drops the states saved after the one restored and
  ignores unknown tokens.

### Regions

Shapes are infinite, a single rectangle exactly as given, banded rectangle sets from combining,
or polygons (rectangles under rotation or shear). Windows' observable rules:
- **Bounds:** a single rectangle's bounds are its floats, negative extents included. A combined
  region's bounds come from its pixels sampled at pixel centers, so they're integers. For
  example, (1..11) ∪ (6..14.5) reports width 14.
- **Negative extents:** a region created from a rectangle with a negative extent is empty.
  `GdipCombineRegionRect` and `GdipSetClipRect` normalize theirs first.
- **Infinite:** ∩ with an infinite region keeps the other operand, and ∪ makes the region
  infinite. The infinite bounds are (−4194304, −4194304, 8388608, 8388608).
- **`GdipGetRegionHRgn`:** returns NULL for an infinite region. Otherwise it builds the GDI region
  from the same pixel rectangles.
- **Not implemented:** combining, bounding or exporting rotated or sheared regions is a named host
  error.

### Pixels

Measured on Windows 11 x86 GDI+ (10.0.26300) into 32-bpp memory DCs. `gdiplus-raster.mjs`
documents each rule.

- **Sampling:** pixel (x, y) is sampled at the integer point (x, y). Half/HighQuality pixel offset
  samples at (x + ½, y + ½). Aliased fills round to 28.4 fixed point. A sample is inside when
  left ≤ x < right on its scanline.
- **Antialiasing:** an 8 × 4 sample grid at x − ½ + i/8, y − ½ + j/4. Coverage is 8 × samples,
  and the effective alpha is (a·c + 128) >> 8. Antialiased fills keep 1/128 × 1/64 precision.
- **Compositing:** premultiplied source-over with exact /255 rounding, the destination's high byte
  included: `div255(s·a) + div255(d·(255 − a))`.
- **The GDI fast path:** an opaque solid brush filling an axis-aligned rectangle (rectangle APIs,
  or a rectangular polygon or path) without antialiasing writes `0x00RRGGBB`, as GDI does. So does
  an opaque `GdipGraphicsClear`. Every other fill writes the composited alpha. A translucent Clear
  copies the premultiplied color.
- **Thin lines:** pens no wider than one device pixel cover the major coordinates
  [⌈a₀⌉, ⌊a₁⌋], so both integer endpoints are included. Half-way ties depend on the pen:
  - **Opaque solid:** toward the end with the smaller major coordinate.
  - **Any other pen:** toward the right end of an x-major line, and down for a y-major line.
  Endpoint order never matters.
- **Wide pens:** the outline of flat caps and miter joins (limit 10), filled by winding. A
  rectangle's outline is therefore exact.
- **Linear gradients:** premultiplied endpoint colors interpolated through a 256-entry table:
  k = ⌊256·t + ½⌋, channel = c₁ + ((c₂ − c₁)·k + 128) >> 8, with tiling.

### Parity per primitive

| Primitive | Parity | Stage evidence |
| --- | --- | --- |
| Status codes, state, transforms, regions, clips, Clear, HRGN export | bit-exact | 450, 10 kernels |
| Aliased rectangle, polygon, ellipse and pie fills, opaque and translucent, under transforms and pixel offset | bit-exact | 451 `FillRectangles`, `FillPolygons`, `ArcPaths` |
| Aliased thin lines, polylines, rectangles; wide-pen rectangles and axis lines | bit-exact | 451 `ThinLines`, `Polylines`, `WidePens` |
| Antialiased rectangles and polygons with straight edges | bit-exact | 451 `Antialiasing` |
| Linear gradients | ±2 per channel; up to 24 tile-boundary pixels take the other end color | 451 `LinearGradients` (65 pixels off by 1, 12 by 2, 24 outliers of 768) |
| Aliased thin strokes along Beziers | up to 5 pixels on the other side of a chord | 451 `ArcStrokes` |
| Antialiased curve edges | ≤ 16 per channel (two of 32 samples) | 451 `AntialiasedEllipse` (27 pixels) |
| Antialiased strokes | ≤ 71 per channel | 451 `AntialiasedStrokes`: GDI+'s antialiased line rasterizer is not reproduced; the host fills the pen outline with 8 × 4 coverage |

The tolerant rows come from GDI+ internals that the probes didn't pin down. GDI+ evaluates
gradients incrementally and rounds tile boundaries through float, and it uses its own Bezier
flattener and antialiased line rasterizer. Adaptive flattening at ½ pixel (antialiased) and
¼ pixel (aliased) came closest: uniform 3–8-step subdivision, sample-grid offsets and finer or
coarser flatness all matched fewer pixels.

### Explicit errors

Each of these is a host `Error` naming the entry. None returns `Ok` silently.
- Dashed pens, and pen alignments other than Center wider than one pixel
- Flipped gradient wrap modes
- `SmoothingModeAntiAlias8x8`
- Rotated-region bounds and combinations
- Drawing on the desktop Graphics
- Window Graphics before the lane C hook exists
- Startup hooks and debug callbacks

Entries the host doesn't provide yet are absent, so CoreLib raises `EntryPointNotFoundException`
naming them (decision 0083). After this decision, 66 of the 139 reached entries are implemented.
The other 73 are images, bitmaps and image attributes (item 4), and fonts, font families and
string formats (item 5), plus textures and the halftone palette.

## Verification

- **Oracle:** Stages 450 and 451 run ordinary C# kernels that P/Invoke the flat API directly, as
  System.Drawing.Common's interop does. Each kernel draws through `GdipCreateFromHDC` into a 32-bpp
  memory DC only, and no window is created. The x86 CLR against the real gdiplus, gdi32 and user32
  is the oracle.
- **Browser:** Edge compiles the same assembly and runs every kernel against `gdiplus-host.mjs` and
  `gdi-host.mjs`.
- **Comparison:** exact kernels mix the GetDIBits hash into their result. Tolerant kernels return
  their status hash, and the runner (`stage-450-gdiplus-graphics-state/gdiplus-stage.mjs`)
  compares their pixels within the table above.

## Addendum: bitmaps and images (Stage 452)

`gdiplus-images.mjs` is a built-in extension of the host.

### Storage

- A bitmap's pixels live in guest memory, at the caller's scan0 or in pages the module appends
  with `memory.grow` and owns, as `com-host.mjs` and `resource-host.mjs` do. `GdipBitmapLockBits`
  therefore returns real guest pointers.
- Pixels stay in the bitmap's own format: 32bppARGB, 32bppPARGB, 32bppRGB or 24bppRGB. Other
  formats are named errors.
- Lane D's #393 exports connect bitmaps to GDI: `bitmapPixels(hbitmap)` and
  `createBitmapFromPixels`.

### Measured rules (Windows 11 x86)

- **Conversions:**
  - Premultiplying is div255(c·a).
  - Unpremultiplying is floor(p · floor(0xff0000/a) / 65536). Alpha 0 and 255 keep their raw
    bytes.
  - Between formats:
    - ARGB→PARGB premultiplies, and PARGB→ARGB unpremultiplies.
    - Either alpha format to 32bppRGB keeps the raw bytes, and to 24bppRGB the color bytes.
    - The opaque formats become alpha 0xff.
  - GetPixel forces 0xff alpha for the opaque formats. SetPixel on 32bppRGB stores the given
    fourth byte.
- **Drawing into bitmaps:**
  - PARGB and 32bppRGB composite on their raw bytes, as an HDC does.
  - ARGB premultiplies, composites, then unpremultiplies.
  - 24bppRGB composites as opaque.
  - There is no GDI fast path, so opaque fills write alpha 0xff.
  - As a drawing source, 32bppRGB is opaque.
- **`GdipGetDC` on a bitmap Graphics:** lends a 32-bpp DIB filled with the sentinel color
  RGB(0x0D, 0x0B, 0x0C), for every format, not the bitmap's pixels. `GdipReleaseDC` writes back,
  as opaque colors, only the pixels GDI changed.
- **LockBits:**
  - A lock of the bitmap's own format exposes its rows. Another format gets a converted copy,
    written back on unlock when the lock was for writing. `ImageLockModeUserInputBuf` uses the
    caller's buffer.
  - A second lock, or GetPixel/SetPixel while locked, returns WrongState.
  - Unlocking an unlocked bitmap returns Win32Error (7).
- **`GdipCreateHBITMAPFromBitmap`:** composites the colors over the background, but keeps the
  source's alpha byte.
- **`GdipCreateBitmapFromHBITMAP`:** makes a 32bppRGB bitmap.
- **DrawImage:**
  - Each destination pixel inside the destination rectangle (the fill rule) steps the source in
    16.16 fixed point: u(x) = sx·65536 + x·du − round(left·65536·scale), with
    du = round(65536·scale), and the same down.
  - NearestNeighbor takes (u + 32768) >> 16. It reads columns past the source rectangle (inside
    the image), but rows outside the source rectangle are transparent.
  - Bilinear, also used for the Default and LowQuality modes, weights with bits 8–15. It rounds
    each row's mix to 8 bits, then the column mix. Samples outside the image are transparent.
  - Unit scale at integer positions copies in every mode.

### Parity

All 13 Stage 452 kernels are bit-exact, including scaled nearest-neighbor and bilinear drawing.

### Explicit errors

- Scaled or fractional drawing in Bicubic and the HighQuality modes, which prefilter the source
- Rotated or mirrored image drawing
- `ImageAttributes` and abort callbacks
- Palettes in `GdipCreateBitmapFromHBITMAP`
- Bottom-up scan0 bitmaps

### Part 2a: ImageAttributes, texture brushes and property items (Stage 452)

Measured on Windows 11 x86; all 20 Stage 452 kernels are bit-exact.

- **Recoloring:** ImageAttributes recolor each straight-ARGB source pixel before sampling, in this
  order:
  1. The remap table: whole-ARGB matches.
  2. Color keys: red, green and blue in range inclusively, alpha ignored, make the pixel
     transparent.
  3. The color matrix, in float32: each channel starts at translation × 255, accumulates
     `channel × m` over the 0..255 channels, then rounds half up and clamps.
     `ColorMatrixFlagsSkipGrays` leaves r = g = b pixels unchanged.
- **Adjust types:** Bitmap-type settings replace the Default ones.
- **Wrap modes:** an ImageAttributes wrap mode replaces DrawImage's transparent outside. Tile
  repeats, the flip modes mirror per axis, and Clamp uses the given color with its bytes taken as
  premultiplied. Windows accepts wrap values above 4; drawing with one is a named error.
- **Saturation:** compositing saturates each channel at 255.
- **Texture brushes:**
  - They tile a snapshot of the image in five wrap modes. Clamp fills only the image area.
  - An invalid wrap fails creation with OutOfMemory.
  - Identity and integer-translation transforms index pixels directly.
  - Axis-aligned scaling samples bilinearly, whatever the graphics' interpolation mode, in
    DrawImage's 16.16 stepping: u(x) = round(65536·c) + x·round(65536·a) for u = a·x + c.
    This is bit-exact, including mirroring (negative) scales (Stage 452 `ScaledTextures` and
    `MirroredTextures`).
  - Rotated or sheared transforms are reported as "texture brush interpolation under a transform".
- **Property items:** memory bitmaps answer PropertyNotFound (19).

Part 2b, streams and codecs (`GdipLoadImageFromStream`, `GdipCreateBitmapFromStream`), is decision
0146: PNG and BMP from host memory streams. Managed IStreams still need lane C2's #360 mechanism. `GdipCreateBitmapFromHICON`
needs the HICON's bitmaps. Both designs are proposed on #329.

### Approximation reports

`createGdiplusHost({ onApproximation })` reports each approximation kind the tolerance table above
lists the first time a drawing uses it: "antialiased strokes", "Bezier flattening", "linear
gradient interpolation" and "texture brush interpolation under a transform". A launch can then say
its pixels are not Windows-exact. The default reports through `console.warn`, as `text-host.mjs`
does for fonts outside its snapshot, so a launch that passes nothing, such as `resource-host.mjs`,
still warns. `strictApproximations: true` instead makes each approximated drawing throw a host
error naming the approximation, for launches that must be Windows-exact.
