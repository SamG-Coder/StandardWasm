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
- **`LookupIconIdFromDirectory(Ex)`:** part 2a fitted a "size first, then depth" rule to
  directories whose entries shared a depth or a size. Part 2b's mixed probes replace it with the
  score below.

### Part 2b: module resources (#417, Stage 483)

- **Touch points (the coordinator approved both, since the files have no active owner):**
  - `win32-host.mjs` exports `moduleImage(handle)`: the PE file image of the executable (handle 1,
    when its file is an asset) or of a manifested DLL that `GetModuleHandleW` resolves. Other
    handles return `undefined`. `resource-host` passes it to `createIconHost({ moduleImage })`.
  - `stage-73 loader/pe.mjs` gains `readPeResourceLanguages(bytes, type, name)`, beside the
    unchanged `readPeResource`. It returns every language of a resource. Names are ids or
    case-insensitive strings (`"#123"` is id 123). A malformed directory throws an error naming
    the level and offset.
- **Loading:** `LoadIconW`/`LoadImageW(IMAGE_ICON or IMAGE_CURSOR)` with an `hInstance` read
  `RT_GROUP_ICON`/`RT_GROUP_CURSOR`, choose an entry, and decode its `RT_ICON`/`RT_CURSOR` image
  as `CreateIconFromResourceEx` does. `LoadIconW` is `LoadImageW(IMAGE_ICON, 0, 0, LR_SHARED |
  LR_DEFAULTSIZE)`; Windows returns the same handle.
- **Size:** cx/cy; else `SM_CXICON`/`SM_CXCURSOR` with `LR_DEFAULTSIZE`; else the chosen image's
  own size. Windows resamples a chosen image of another size (it smooths); the host names it.
- **Choice (`LookupIconIdFromDirectoryEx`, which LoadImage uses; measured with mixed sizes and
  depths):** each entry scores its size cost plus a depth cost, and the lowest score wins.
  - Size cost, per axis: a larger entry costs its excess, a smaller one twice its shortfall.
  - Depth cost: 2 × (32 − bits), or 2 × (bits − 1) with `LR_MONOCHROME`.
  - A tie goes to the higher bit depth, then to the earlier entry.
  - bits is `wBitCount`, or log2(`bColorCount`) when that is zero, or 8 with neither. An entry
    above 32 bits is a named error.
  - The target is cx × cy. A zero size means the system metric with `LR_DEFAULTSIZE`, and the
    first entry's size without it.
- **Cursor directories:** Windows reads `CURSORDIR` entries with the icon layout. The low byte of
  the WORD width is the width, and the high byte (0, so 256) the height. Below 256 pixels,
  therefore, only width and depth choose.
- **Language:** `LANG_NEUTRAL` first, then the host's `uiLanguage` (default en-US, the oracle
  machine's UI language), then the first language in the directory. Windows also tries other user
  and system defaults before its fallbacks; an en-US machine cannot tell those apart.
- **Names and errors:** string names match case-insensitively. A missing group, including one
  that exists only as the other kind, fails with `ERROR_RESOURCE_TYPE_NOT_FOUND` (1813).
- **Sharing:** `LR_SHARED` returns one handle per module, kind, name and size. `DestroyIcon`
  returns TRUE and leaves it valid. Without `LR_SHARED`, each call creates an icon.
- **Drawing:** `DrawIconEx` at another size stretches the loaded image. It does not go back to the
  resource, unlike the system icons.
- **Monochrome icons:** a 1-bpp image whose color table is black and white, in either order, is a
  monochrome icon. This holds for `CreateIconFromResourceEx` too. `GetIconInfo` then reports no
  color bitmap and a mask twice as tall: the AND rows, then the XOR rows. A 1-bpp image with a
  colored table stays a color icon.
- **Named errors:** an `hInstance` without a module image; an image with no resource directory;
  a group naming a missing image; resampling; load flags other than `LR_SHARED` and
  `LR_DEFAULTSIZE` (for example `LR_MONOCHROME`, which Windows converts); `LR_LOADFROMFILE`;
  `IMAGE_BITMAP`.
- **Not covered:** non-manifested managed DLLs (their `GetModuleHandleW` still goes to the
  native-library providers, unchanged); `LoadCursorW(hInstance, …)`, which is lane C3's entry.

## Verification

Stage 483 also loads the fixture's own Win32 resources. `IconResources.res` is drawn from
formulas by `make-icon-resources.mjs` and linked through `<Win32Resource>`. On Windows the CLR
maps the fixture through the loader, so `GetModuleHandleW("SystemIconFixture.dll")` finds it. The
stage harness stands in for win32-host with that one module. Stage 73 checks
`readPeResourceLanguages` against the native manifests and a corrupted directory. Stage 74's
`verify-win32-host` checks `moduleImage`.

Stage 480 runs ordinary C# kernels that build icon images in memory and draw them into 32-bpp
memory DCs. The x86 CLR against real user32 and gdi32 is the oracle. All seven kernels are
bit-exact in Edge, including `GetIconInfo`'s mask and color bitmaps and the 1-bpp blits.
