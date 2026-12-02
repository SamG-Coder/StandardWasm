# 0149 · GDI+ fonts and font families

Status: proposed by lane D2 of #329 (Claude), assigned by the coordinator from lane F's Stage 401
startup capture. It shares one font model with lane D's GDI+ text (Stages 453–454), agreed on
#329. It builds on decision 0135.

## Problem

WinForms binds GDI+ fonts at startup. It calls `GdipCreateFontFromLogfontW` for the system font,
`GdipCreateFont`, the font queries (`GetFontSize/Unit/Style/Height`, `GetLogFontW`) and the family
queries (`GetFamily`, `GetFamilyName`, `GetEmHeight`, `GetLineSpacing`). The browser host had no
GDI+ fonts. GDI+ metrics are font design units, which lane D's GDI snapshot does not hold.

## Decision

- **`tools/GdiPlusFontFamilies`** captures `gdiplus-font-families.json` on Windows. For each face
  (Segoe UI, Microsoft Sans Serif, Tahoma, Arial, Times New Roman, Courier New) it records the
  family name and, per style, em height, cell ascent, cell descent and line spacing. Lane D's
  DrawString and MeasureString read the same table.
- **`gdiplus-fonts.mjs`** is a GDI+ host extension.
  - Families are `{ kind: "fontfamily", face }`, one interned handle per face.
  - Fonts are `{ kind: "font", face, size, unit, style }`. Faces use text-host.mjs's names.
  - It exports, on the GDI+ context, `fontOf(handle)`, `fontEmPixels(font, graphics)` and
    `fontFamilies` for lane D. It also exports the pure `heightGivenDpi`, `heightInGraphics` and
    `emPixels`.
- **Wiring:** `resource-host.mjs` passes the extension to `createGdiplusHost`, and `gdi-assets.mjs`
  serves the module and the table.

## Measured rules (Windows 11 x86, Stage 485)

### Families

- Lookup is case-insensitive. "MS Shell Dlg" is Microsoft Sans Serif and "MS Shell Dlg 2" is
  Tahoma. A missing name fails with FontFamilyNotFound (14), and a null name with
  InvalidParameter.
- A face has one shared handle:
  - `GdipCloneFontFamily`, `GdipGetFamily` and the generic families (Microsoft Sans Serif, Times
    New Roman, Courier New) return it.
  - `GdipDeleteFontFamily` returns Ok and leaves it valid.
- Every style value, out-of-range ones included, is available with the same design metrics. The
  metrics are written as 16-bit values.
- `GdipGetFamilyName` writes the name and its terminator and leaves the rest of the buffer.

### `GdipCreateFont`

- InvalidParameter for a size ≤ 0, for the Display unit, for units outside World–Millimeter and
  for a null family.
- The style value is kept as given.
- A clone is a new handle.

### Heights

Every step is float32.
- **`GdipGetFontHeightGivenDPI`:** spacing(float(size × dpi) / unitsPerInch). unitsPerInch is 72,
  1, 300 or float32(25.4); spacing(e) = float(e × lineSpacing) / emHeight. DPI 0 gives 0.
- **`GdipGetFontHeight`:** spacing(size × float(float(96 / font unitsPerInch) / page)). Page is the
  page scale for Display and Pixel pages, and float(96 × scale) / page unitsPerInch otherwise.
- **Pixel and World fonts:** both entries return spacing(size) without conversion.

### `GdipGetLogFontW`

- `lfHeight` is −round(em pixels). A physical unit converts at 96 dpi. Pixel and World sizes are
  taken in the Graphics' page units.
- `lfWeight` is 700 for bold and 400 otherwise, followed by the italic, underline and strike-out
  bytes.
- Every other field is 0, `lfCharSet` included. Only the face name and its terminator are written.

### `GdipCreateFontFromLogfontW`

- A negative `lfHeight` makes a World-unit font of size −lfHeight. −1 makes size 2.
- Weight ≥ 600 is bold. Italic, underline and strike-out set style bits 2, 4 and 8.
- An empty face maps to Arial.

## Named errors

The host cannot tell what Windows would answer here:
- A family name outside the snapshot. Windows answers 14 only for faces it lacks.
- A LOGFONT face outside the snapshot. Windows' font mapper picks a fallback, Arial for the
  probed LOGFONT.
- An `lfHeight` ≥ 0. GDI's cell-height mapping reads each font's VDMX table: 12 → 9, 15 → 12,
  0 → 18 for Segoe UI.
- Private font collections.
- A Graphics argument that is not a Graphics. Windows dereferences it.
