# Stage 526 · GDI+ grid-fitted DrawString

Run `npm run demo -- stage-526-gdiplus-text-drawing` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test`.

Lane D of #329, [decision 0230](../../docs/decisions/0230-gdiplus-grid-fitted-text.md). Ordinary C#
kernels draw text with `GdipDrawString` and `SingleBitPerPixelGridFit` into 32-bpp memory DCs (no
window). The x86 CLR is the oracle, and every kernel's pixels must match in Edge bit for bit.

- **`SegoeTypographic`:** Segoe UI regular, bold and italic at 11, 12, 13, 16 and 18 px,
  `GenericTypographic`, at integer and fractional origins
- **`SegoeDefault`:** the default format (null and `GenericDefault`): em/6 padding and tracked
  fitting
- **`OtherFaces`:** Microsoft Sans Serif and Tahoma (regular and bold), and 9 pt and 8.25 pt fonts
- **`ColorsAndClip`:** colored brushes on a colored background, a clip rectangle, empty text
- **`AntiAliasedText`:** the AntiAlias hint, which the host reports as a named error; this kernel
  expects the error

The glyphs and hinted advances come from `gdiplus-glyphs.json`. `tools/GdiPlusGlyphs` captured it
on Windows 11 x86 and checked the placement model against whole-string renders.
