# Stage 528 · GDI+ line fitting with spaces

Run `npm run demo -- stage-528-gdiplus-text-fitting` on Windows with the .NET 10 SDK, the x86 runtime
and Microsoft Edge, after `npm test`.

Lane D of #329, [decision 0230](../../docs/decisions/0230-gdiplus-grid-fitted-text.md). Ordinary C#
kernels draw lines with several spaces through `GdipDrawString` into 32-bpp memory DCs (no window).
They use `SystemDefault` (drawn first, so it means ClearType), `ClearTypeGridFit` and
`SingleBitPerPixelGridFit`, with `GenericTypographic`, at fractional origins.

When a grid-fitted line is wider than its ideal width, GDI+ takes the excess away in this order:
1. 1 px from the last glyph's advance.
2. From the spaces, spread evenly, each down to half its ideal width.
3. 1 px each from the glyphs before the last, working back from the end.

The x86 CLR is the oracle, and every kernel's pixels must match in Edge bit for bit.

- **`SegoeRegular`, `SegoeLarger`, `SegoeBold`:** Segoe UI at 11, 12, 16 and 18 px. The 13 px
  records keep the basic rule, which declines lines with spaces that need two or more pixels.
- **`Tahoma`:** 13 and 16 px
- **`SansSerif`:** Microsoft Sans Serif at 11 and 16 px, without the lines of narrow i's (their
  shortfall reaches GDI+'s widening, a named error)
