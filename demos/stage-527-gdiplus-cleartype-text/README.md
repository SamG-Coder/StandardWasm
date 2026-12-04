# Stage 527 · GDI+ ClearType DrawString

Run `npm run demo -- stage-527-gdiplus-cleartype-text` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test`.

Lane D of #329, [decision 0230](../../docs/decisions/0230-gdiplus-grid-fitted-text.md). Ordinary C#
kernels draw ClearType text with `GdipDrawString` through Graphics over 32-bpp memory DCs (no window),
as WinForms paints. They use `ClearTypeGridFit` and the default `SystemDefault` hint, which is drawn
first in every kernel. GDI+ fixes what `SystemDefault` means at the process's first text drawing,
and when it comes first, it means ClearType. The x86 CLR is the oracle, and every kernel's pixels
must match in Edge bit for bit.

- **`SegoeClearType`:** Segoe UI regular, bold and italic at 11, 12, 13, 16 and 18 px (italic 12 px is
  not in the ClearType capture), both hints, at fractional origins
- **`ColorsDefaultAndClip`:** colored text on colored backgrounds through GDI+'s ClearType blend
  table, the default format, a clip rectangle
- **`OtherFaces`:** Microsoft Sans Serif and Tahoma (regular and bold), and 9 pt and 8.25 pt fonts

The glyph levels, natural widths and blend table come from `gdiplus-glyphs.json`. `tools/GdiPlusGlyphs`
captured it on Windows 11 x86 and checked it against whole-string renders in color.
