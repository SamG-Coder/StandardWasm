# 0230 · GDI+ grid-fitted text drawing

Status: proposed by lane D of #329 (Claude), Stage 526. It builds on decision 0205 (GDI+ text
measurement) and lane D2's font model (decision 0149).

## Problem

`Graphics.DrawString` reaches `GdipDrawString`. Decision 0205 found two gaps between GDI+
grid-fitted text and lane D's GDI glyph snapshot (decision 0117):

- **Glyph images:** GDI+'s mono glyphs are not GDI's for Tahoma and Microsoft Sans Serif.
- **Glyph placement:** GDI+ moves some glyphs off GDI's hinted advances.

## Measurements

The measurements were taken on Windows 11 x86 with SingleBitPerPixelGridFit. Glyph positions were
extracted from whole-string renders by matching each glyph's lone ink, over 852 strings in three
faces at 11, 12, 13 and 16 px.

- **Hinted advances:** grid-fitted glyphs start at GDI's NONANTIALIASED_QUALITY advances at the em
  size.
- **Fitting:** GDI+ then fits the line to its ideal width.
  - **Target:** the sum of design advances × em / emHeight, tracked ×1.03 per character outside
    the typographic layout (decision 0205). It is truncated to 1/16 px and rounded half down, so
    a fraction between 0.5 and 0.5625 still rounds down.
  - **Excess:** the hinted width minus the target.
  - **Removal:** when the excess is positive, it comes off 1 px per advance. The last glyph's
    advance goes first, then the glyphs before it from the end, skipping spaces. This is not
    Uniscribe's `ScriptJustify`, although the counts agree.
  - **Shortfall:** when the excess is negative, the line stays at hinted advances, except for a
    rare widening once the shortfall reaches 12 px or more.
- **Spaces:** when cuts land on spaces, GDI+ spreads them by a rule that depends on position, and
  a single space can lose 2 px in Tahoma 12.
- **Default format:** lines with an excess of 2 or more do not follow the rule above.
- **Origin:** it rounds half up in x and in y. The default format first adds em/6 in x.

## Decision

- **`tools/GdiPlusGlyphs`** captures `gdiplus-glyphs.json` as x86.
  - **Records:** Segoe UI regular, bold and italic; Microsoft Sans Serif regular; Tahoma regular
    and bold. Each at 11, 12, 13, 16 and 18 px.
  - **Contents:** per record, every character's hinted advance and its GDI+ mono ink drawn alone.
  - **Check:** it composes about 60 strings per record at the model's positions. Four origins
    (fractional ones included) are tried in both layouts, and the result must equal GDI+'s own
    rendering.
  - **Exclusions:** a record with any mismatch is left out and listed under `excluded`. Tahoma
    12 px regular is excluded ("WWWW"). Microsoft Sans Serif bold is synthetic bold whose glyphs
    leave GDI's advances, so it is not captured.
- **`gdiplus-glyphs.mjs`** decodes the capture and implements the fitting.
  - **Declined lines:** `fitLine` declines a line, which the host reports as a named error, in
    three cases:
    - a shortfall of 12 px or more;
    - an excess of 2 or more with a space before the last glyph;
    - an excess of 2 or more outside the typographic layout.
  - **Coverage:** with these gates, the model reproduced every accepted case: 717 of 852 measured
    strings, and every capture check.
- **`gdiplus-text.mjs`'s `GdipDrawString`** supports one configuration:
  - SingleBitPerPixelGridFit, with an opaque solid brush;
  - text drawn at a point, near-aligned, without leading or trailing spaces;
  - Display or Pixel pages without a world transform;
  - captured faces, styles and sizes. Point sizes resolve to whole pixels per em within float32
    error.
  Everything else is a named error, including the other hints, among them the default
  `SystemDefault`.

## Next

- ClearTypeGridFit and SystemDefault (ClearType glyph images plus GDI+'s own blend table, decision
  0205).
- Layout rectangles and alignment.
- The space-distribution and widening rules.
- The default format's excess rule.

## Verification

Stage 526 compares five kernels with the x86 CLR pixel for pixel in Edge, and all of them match:

- Segoe UI in three styles at five sizes, at fractional origins
- the default format
- Microsoft Sans Serif and Tahoma, including point sizes
- colors on a colored background, and clipping
- the named error for AntiAlias
