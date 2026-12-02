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

`GetIconInfo` is a named error until lane D's `gdi.createMonochromeBitmap` exists (requested on
#329). It needs a 1-bpp mask bitmap.

### Part 2

`LoadIconW` and `LoadImageW(IMAGE_ICON)` follow in part 2: system icons from a Windows snapshot,
and `RT_GROUP_ICON`/`RT_ICON` resources from the launched executable. WinForms' startup doesn't
reach them.

## Verification

Stage 480 runs ordinary C# kernels that build icon images in memory and draw them into 32-bpp
memory DCs. The x86 CLR against real user32 and gdi32 is the oracle. Five kernels are bit-exact
in Edge. `IconInfoBitmaps` is expected to fail in the browser with the named GetIconInfo error
until the mask bitmap export lands.
