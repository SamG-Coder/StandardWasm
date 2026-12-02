# 0139 · Icons and created cursors in the browser host

Status: proposed by lane D2 of #329 (Claude). It builds on decision 0116 (the GDI host), decision
0126 (lane C3's system cursors) and decision 0135 (GDI+).

## Problem

Every WinForms `Form` loads its default icon. `Icon` reads WinForms' embedded `wfc` icon, which
has 16, 32, 48 and 64-pixel 32-bpp and 8-bpp entries and 256-pixel PNG entries. Icon then hands
the best entry to `CreateIconFromResourceEx`, and later draws, copies, converts and destroys the
HICON. The Stage 117 census reaches five icon entries: `CreateIconFromResourceEx`,
`GetIconInfo`, `DrawIconEx`, `CopyImage` and `DestroyIcon`, plus `DestroyCursor` and
`GdipCreateBitmapFromHICON`.

## Decision

### Ownership

`demos/stage-74-executable-entry/icon-host.mjs` owns created icons and cursors:
- **Registration:** `resource-host.mjs` registers it next to the GDI host, and `launch-server.mjs`
  serves it.
- **Handles:** its own handle range, clear of lane C3's shared system cursors (`0x10000 + IDC_*`).
- **GDI+:** `iconImage(hicon)` gives the GDI+ host what it needs for
  `GdipCreateBitmapFromHICON`.

Lane C3 keeps `LoadCursorW`, `SetCursor` and the CSS cursors.

### Measured rules

Windows 11 x86, drawn into memory DCs only (Stage 480):
- **Image format:**
  - An icon image is a `BITMAPINFOHEADER` with doubled height, a color table for 1, 4 and 8 bpp,
    bottom-up XOR rows, then 1-bpp AND rows, both 4-byte aligned.
  - A cursor image starts with its hotspot. An icon's hotspot is (width/2, height/2).
- **Alpha icons:** a 32-bpp image with any nonzero alpha is an alpha icon. `DrawIconEx(DI_NORMAL)`
  premultiplies with `floor(c·a/255)` and AlphaBlends, ignoring the mask. That is gdi-host's
  `composite`.
- **Other icons:** they draw the mask with SRCAND, then the colors with SRCINVERT, through the GDI
  host's BitBlt and StretchBlt.
- **Single modes:** `DI_MASK` and `DI_IMAGE` alone copy the mask (0 black, 1 white) or the color
  bits, alpha byte included.
- **Stretching:** nearest-neighbor.
- **`GetIconInfo`:** a 1-bpp mask of the icon's size and a 32-bpp color DDB holding the stored XOR
  pixels.
- **Lifetime:**
  - A second `DestroyIcon` fails with `ERROR_INVALID_CURSOR_HANDLE` (1402).
  - Destroying a shared system cursor returns TRUE and leaves it loaded.
  - `CopyImage(IMAGE_ICON)` returns a new handle, and `LR_COPYDELETEORG` destroys the source.
- **`GdipCreateBitmapFromHICON`:** a 32bppARGB bitmap that keeps only the mask. Masked pixels
  become transparent and the rest opaque, and the icon's own alpha is dropped.

### Explicit errors

Each is a host error naming the entry:
- PNG-compressed images
- resampling at creation: `CreateIconFromResourceEx` with a size other than the image's, which
  Windows smooths
- `CopyImage` resampling and `IMAGE_BITMAP`
- `DrawIconEx` flicker brushes and animation steps
- drawing or copying system cursors

### 1-bpp bitmaps in gdi-host

`GetIconInfo` needs a 1-bpp mask, so `gdi-host.mjs` gains 1-bpp bitmaps in the shape lane D chose
on #329: `{ kind: "bitmap", bitsPerPixel: 1, rows }`, with top-down, WORD-aligned rows.
- **Creation:** guest `CreateBitmap(w, h, 1, 1, bits)` and `gdi.createMonochromeBitmap(width,
  height, rows)` make them.
- **Reading:** `bitmapPixels` returns `{ width, height, bitsPerPixel: 1, rows }`.
- **`GetObject`:** reports the WORD-aligned stride, as before.
- **Measured on Windows (Stage 480 `MonochromeBitmaps`):**
  - `GetDIBits` to 32 bpp reads 1 bits as white (0x00FFFFFF) and 0 bits as black.
  - As a BitBlt/StretchBlt source for a color DC, 0 bits take the destination's text color and 1
    bits its background color before the raster operation.
- **Drawing into 1-bpp bitmaps** stays a named error.

### Part 2a: system icons and icon directories (#417, Stage 483)

- **`LoadIconW(NULL, IDI_*)`:** ids 32512–32518 return one shared 32×32 32-bpp icon each. An
  unknown id or a string name fails with `ERROR_RESOURCE_TYPE_NOT_FOUND` (1813).
- **`LoadImageW(NULL, id, IMAGE_ICON, cx, cy, flags)`:** returns the same shared icon whatever size
  is asked, but only with `LR_SHARED`. Without it, it fails with 1813.
- **Lifetime:** shared icons survive `DestroyIcon`/`DestroyCursor`, which return TRUE.
- **Drawing at other sizes:** a shared icon keeps its resource. At another size, `DrawIconEx`
  draws that size's own frame rather than stretching the 32-pixel image.
- **The snapshot:** `tools/SystemIconSnapshot` captures the images and their 16, 24 and 48-pixel
  frames through public APIs only, writing `system-icons.json`. The frames are read back from
  `DrawIconEx` itself (DI_IMAGE color bits, alpha included, and DI_MASK), because `CopyImage` with
  `LR_COPYFROMRESOURCE` resamples instead. Other sizes are a named error.
- **`LookupIconIdFromDirectory(Ex)`:** picks the GRPICONDIR entry by a size cost, where larger
  entries cost their excess and smaller ones twice their shortfall, with ties going to the
  earlier entry. A zero size means 32 with `LR_DEFAULTSIZE`, and the first entry's size without
  it. Among the cheapest, `LR_MONOCHROME` takes the lowest depth; otherwise the highest up to 32.
  This fits every probed case. Cursor directories are a named error.

### Part 2b

Module resources follow (#417): `LoadIconW`/`LoadImageW` with an `hInstance`, through
`RT_GROUP_ICON` → `LookupIconIdFromDirectoryEx` → `RT_ICON` → `CreateIconFromResourceEx`. They need
a win32-host `moduleImage` export and a language-aware PE resource reader.

## Verification

Stage 480 runs ordinary C# kernels that build icon images in memory and draw them into 32-bpp
memory DCs. The x86 CLR against real user32 and gdi32 is the oracle. All seven kernels are
bit-exact in Edge, including `GetIconInfo`'s mask and color bitmaps and the 1-bpp blits.
