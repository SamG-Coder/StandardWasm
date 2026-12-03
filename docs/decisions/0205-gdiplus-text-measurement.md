# 0205 · GDI+ string formats and text measurement

Status: proposed by lane D of #329 (Claude), Stage 525. It builds on lane D2's font model (decision
0149) and the GDI+ host (decision 0135).

## Problem

`Graphics.MeasureString` and `Graphics.DrawString` reach `GdipMeasureString`, `GdipDrawString` and
the string-format entries. WinForms' font autoscaling measures text with `MeasureString`. The
browser host had no string formats and no GDI+ text layout. GDI+ lays text out in float32 design
units, independently of GDI's hinted advances, so lane D's GDI snapshot (decision 0117) does not
answer it.

## Decision

- **`tools/GdiPlusAdvances`** captures `gdiplus-advances.json` on Windows x86. It records, for every
  face of `gdiplus-font-families.json` and each style (regular, bold, italic, bold italic), the
  design advance of each character in the GDI text ranges. 0xFFFF marks a character the face has
  no glyph for, and 0xFFFE the soft hyphen, which GDI+ lays out specially.
  - The tool reads an advance as `GenericTypographic` `MeasureString` of the character at an em
    size equal to the em height.
  - It then checks both width rules below for every character, at three em sizes and every
    `TextRenderingHint`. Any mismatch stops the capture.
  - It must run as x86. x64 GDI+ rounds some results one ulp differently (measured for a space at
    13.33 px).
- **`gdiplus-text.mjs`** is a GDI+ host extension. Its string formats are
  `{ kind: "stringformat", flags, align, lineAlign, trimming, hotkeyPrefix, typographic }`.
  - The generic formats are shared objects that `GdipDeleteStringFormat` leaves alive.
  - Typographic layout belongs to `GenericTypographic` and its clones only. It is not a flag: a
    format created with the same flags measures with padding.
- **Measurement model.** All arithmetic is float32 and identical at every hint.
  - **Width:** each advance is scaled as `float32(float32(units × em) / emHeight)`.
  - **Other formats:** each advance is first tracked to `round(advance × 1.03)`, before scaling.
    Then `pad = float32(em × float32(1/6))` is added twice, one addition at a time. The height
    gains `float32(em / 8)`.
  - **Trailing spaces:** without `MeasureTrailingSpaces`, GDI+ measures the whole line, then
    subtracts each trailing space's width in turn. This is not the width of the trimmed text.
  - **Height:** the cell, ascent plus descent, not the line spacing. The two differ for faces with
    a line gap, such as Arial.
  - **Bounding box:** aligned in the layout rectangle (near, center, far), or to the layout point
    when the extent is 0.
- **Named errors:**
  - text features: line breaks, tabs, hotkey prefixes on text containing `&`, right-to-left or
    vertical text
  - layout: wrapping or clipping by the layout rectangle
  - coordinates: page units other than Display and Pixel, world transforms
  - characters: anything outside the capture, without a glyph, or the soft hyphen
  - `GdipDrawString`.

## Why DrawString waits

The probes on Windows 11 found two gaps between GDI+ grid-fitted text and the GDI glyph snapshot:

- **Glyph images:** under `SingleBitPerPixelGridFit`, GDI+ glyphs are GDI's mono glyphs for Segoe
  UI, but not for Tahoma or Microsoft Sans Serif. Even two-character strings differ.
- **Glyph placement:** glyphs usually sit at GDI's hinted advances, but GDI+ re-fits some lines
  towards their ideal width.
  - For example, Segoe UI at 11 px moves spaces and single glyphs by a pixel.
  - Neither hinted advances, rounded ideal positions, nor spreading the difference over spaces
    reproduces every case.

Exact DrawString therefore needs a GDI+ glyph capture and the re-fitting rule. Until then it is a
named error, not an approximation.

## Verification

Stage 525 runs seven kernels through the x86 CLR and Edge, bit for bit:

- string formats
- `GenericTypographic` and default measurement over six faces, four styles and several sizes,
  including the 1.03 tracking ties and every hint
- font units
- layout rectangles and alignment
- arguments
- `DrawString`'s named error
