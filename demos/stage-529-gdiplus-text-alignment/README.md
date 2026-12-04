# Stage 529 · GDI+ DrawString in layout rectangles

Run `npm run demo -- stage-529-gdiplus-text-alignment` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test`.

Lane D of #329, [decision 0230](../../docs/decisions/0230-gdiplus-grid-fitted-text.md). Ordinary C#
kernels draw words in fractional layout rectangles with all nine alignments (near, center and far
in each direction), as WinForms draws a label's text. They use 32-bpp memory DCs (no window).

GDI+ aligns the line's `MeasureString` box in the rectangle. A center or far line then moves by half
or all of its shortfall: how far the hinted line falls short of its target width. That target is
the line's ideal width, cut to 1/16 px and rounded half down in `GenericTypographic`, and rounded
half up in the default format. The origin then rounds half up. The x86 CLR is the oracle, and every
kernel's pixels must match in Edge bit for bit.

- **`MonoTypographic`, `MonoDefault`:** `SingleBitPerPixelGridFit` in both layouts
- **`ClearTypeTypographic`, `ClearTypeDefault`:** `SystemDefault` (drawn first, so ClearType) and
  `ClearTypeGridFit`

Each kernel covers Segoe UI at 11, 12 and 16 px.
