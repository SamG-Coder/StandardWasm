# Stage 525 · GDI+ string formats and MeasureString

Run `npm run demo -- stage-525-gdiplus-text-measurement` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test`.

Lane D of #329, [decision 0205](../../docs/decisions/0205-gdiplus-text-measurement.md). Ordinary C#
kernels call GDI+'s string-format entries and `GdipMeasureString`, as `Graphics.MeasureString` and
WinForms' autoscaling do. Their Graphics come from memory DCs only (no window). The x86 CLR is the
oracle, and every kernel must match in Edge bit for bit. Each kernel's record comes back as the pixels
of a 32-bpp bitmap, so a mismatch names its first differing values.

- **`StringFormats`:** created, generic and cloned formats; flags, alignment, line alignment,
  trimming and hotkey prefix, with out-of-range values; the shared generic objects
- **`TypographicMeasure`:** `GenericTypographic` over six faces, four styles and four sizes, with
  trailing spaces counted and a layout origin
- **`DefaultMeasure`:** the default format (null, `GenericDefault`, created, and one created with
  `GenericTypographic`'s flags): padding, tracking, the taller line, trailing spaces, every
  `TextRenderingHint`
- **`FontUnits`:** fonts in points and other units through Display and Pixel pages
- **`LayoutRectangles`:** alignment and line alignment at a point and in a rectangle
- **`Arguments`:** lengths, empty text and null arguments
- **`DrawText`:** `GdipDrawString` with the default `SystemDefault` hint as the process's first text
  drawing, which draws ClearType (Stage 527, decision 0230)

The advance widths come from `gdiplus-advances.json`, which `tools/GdiPlusAdvances` captured on
Windows 11 x86, checking its width rules character by character.
