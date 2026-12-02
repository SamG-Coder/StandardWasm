# Stage 485 · GDI+ fonts and font families

Run `npm run demo -- stage-485-gdiplus-fonts` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge, after `npm test`.

Lane D2 of #329, [decision 0149](../../docs/decisions/0149-gdiplus-fonts.md). Ordinary C# kernels
call GDI+'s font and font-family entries. Their Graphics come from memory DCs only (no window).
The x86 CLR is the oracle, and all nine kernels must match in Edge. Each kernel's record comes back
as the pixels of a 32-bpp bitmap, so a mismatch names its first differing values.

- **`FamilyLookup`:** names, case, the MS Shell Dlg substitutes, generic families, clones and
  deletion
- **`FamilyMetrics`:** em height, cell ascent and descent, line spacing and style availability for
  six faces and nine style values
- **`CreateFonts`:** every unit and size edge, any style value, clones, and the shared family handle
- **`FontHeights`:** `GdipGetFontHeight` through six page units and scales, and
  `GdipGetFontHeightGivenDPI` at eight DPIs, for four font units and nine sizes
- **`LogFonts`:** `GdipGetLogFontW` for units, sizes, styles and faces
- **`FontsFromLogFonts`:** `GdipCreateFontFromLogfontW` heights, weights, flags and faces, and the
  round trip
- **`MissingFamily`, `LogFontUnknownFace`, `LogFontCellHeight`:** the cases decision 0149 leaves as
  named errors. These kernels expect the error.

The design metrics come from `gdiplus-font-families.json`, which `tools/GdiPlusFontFamilies`
captured on Windows 11.
