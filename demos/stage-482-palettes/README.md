# Stage 482 · GDI palettes and the GDI+ halftone palette

Run `npm run demo -- stage-482-palettes` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge, after `npm test`.

Lane D2 of #329, [decision 0141](../../docs/decisions/0141-gdi-palettes.md). Ordinary C# kernels
call gdi32's palette entries and GDI+'s halftone palette on 32-bpp memory DCs (no window). The x86
CLR is the oracle, and all four kernels must match in Edge.

- DEFAULT_PALETTE: its 20 entries, ranges, null-buffer counts, `GetObject`,
  `GetNearestPaletteIndex`, and deleting the stock object
- `CreatePalette` with valid and invalid versions and counts, `GetPaletteEntries` clamping, and
  `SetPaletteEntries`, including on the stock palette
- `SelectPalette`/`RealizePalette` on a true-color memory DC: invalid selections, refused deletion
  of a selected palette, and `GetSystemPaletteEntries`
- `GdipCreateHalftonePalette`: distinct handles on each call, the 256 entries, and double
  deletion
