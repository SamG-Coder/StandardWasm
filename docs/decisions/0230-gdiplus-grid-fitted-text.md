# 0230 · GDI+ grid-fitted text drawing

Status: proposed by lane D of #329 (Claude), Stages 526 to 529. It builds on decision 0205 (GDI+ text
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

## Layout rectangles (Stage 529)

These were measured on 144 rectangle draws: fractional rectangles, nine alignments, three sizes and
both layouts. Each draw equals the same line drawn at some point, so a rectangle only moves the
origin.

- **Vertical:** y = the rectangle's y + (none, half, or all) of (height − the `MeasureString`
  height), rounded half up.
- **Horizontal:** the `MeasureString` box is aligned the same way. A center or far line then moves
  further right by half or all of its shortfall. The shortfall is how far the hinted line falls
  short of its target width, or 0 when the line is fitted down.
  - In `GenericTypographic`, that target is the fitting target above.
  - In the default format, the target is the tracked ideal width rounded half up. That rule
    reproduced all 72 default-format rows.
  - Then the default format's em/6 is added, and the origin rounds half up.
- **Host, supported:** rectangles with every alignment.
- **Host, named errors:**
  - text wider or taller than its rectangle (wrapping, line limits);
  - alignment against an extent of 0;
  - a rectangle whose clip would cut ink: GDI+ clips to the layout rectangle unless `NoClip`, and
    the host draws only lines that stay inside the rectangle's whole pixels.

## Spaces (Stage 528)

The rule for spaces comes from controlled lines (`l l l …` with 1 to 10 spaces at em sizes 9 to 32)
and the 852 measured strings.

- **Order:** after the last glyph's 1 px, the excess goes to the spaces before it, then to the
  glyphs from the end.
- **Cap per space:** each space may give up its hinted width less half its ideal width, rounded
  up. That is 1 px for Segoe UI 11 px and 2 px for Tahoma 12 px, where a space loses 2 px.
- **How many:** the spaces take k = min(excess, cap × m) cuts, where m is the number of spaces.
- **Spreading:** an accumulator starts at 0.5. At each space it adds the step k/m, rounded to
  float32, and cuts that space while the sum exceeds 1, subtracting 1 each time. The step is
  rounded to float32, but the sum is kept in higher precision (x87 on x86).
  - That precision is what puts the single cut for 6 spaces at the third space, and for 8 spaces
    at the fifth.
  - The rule reproduced all 28 controlled (spaces, cuts) patterns.
- **Tail:** the glyph-from-the-end pass also skips a glyph whose following space was cut.
- **Default format:** lines with an excess of 2 or more fit to a larger target than the
  typographic rule. The extra width is neither proportional to the em nor constant, so these
  lines stay a named error.
- **Capture:** the tool checks the full rule per record and mode, with space-heavy test strings
  added. Where any string fails, the record keeps the basic rule, which declines lines with spaces
  and an excess of 2 or more. The record says which (`monoSpaces`, `clearTypeSpaces`). Segoe UI
  13 px (regular and bold), Microsoft Sans Serif 13 px mono and Tahoma bold 12 px ClearType keep
  the basic rule.

## ClearType and SystemDefault (Stage 527)

These were measured through an HDC-backed Graphics, which is how WinForms paints.

- **ClearTypeGridFit:** GDI+'s own ClearType glyphs. They match neither GDI's ClearType nor
  `ExtTextOut` at any quality.
  - **Glyph images:** each glyph carries levels 0..6 per color channel. Drawn black on white, the
    channel values are 255, 224, 191, 156, 116, 72 and 0. A glyph's levels don't depend on its x
    position.
  - **Overlaps:** where glyphs overlap, levels add per channel, capped at 6.
  - **Placement:** the same line fitting as mono, but with GDI's `CLEARTYPE_NATURAL_QUALITY`
    widths. Those widths must be read on a DC that can show ClearType, such as a 32-bpp DIB. A new
    memory DC holds a 1-bpp bitmap, and on it GDI reports the widths without ClearType.
  - **Blending:** GDI+'s own table, captured for every grey text/destination pair at each level, in
    GDI's three-kind model (decision 0117). A pixel no glyph touches keeps the destination. A pixel
    at 6 in all three channels takes the exact text color. Every other pixel blends each channel
    through the table.
- **SystemDefault:** GDI+ fixes its meaning, process-wide, at the process's first text drawing.
  - If that drawing used `SystemDefault`, as WinForms does, `SystemDefault` then draws exactly as
    ClearTypeGridFit, with font smoothing set to ClearType.
  - If the first drawing used another hint, `SystemDefault` draws mono for the rest of the process.
    The host doesn't model that case and reports a named error.
- **Capture:** `tools/GdiPlusGlyphs` draws `SystemDefault` first.
  - **Records:** it stores the natural widths and ClearType levels per record, plus the blend
    table (`clearTypeBlend`).
  - **Checks:** each ClearType record is checked on about 60 strings at four origins and in four
    color pairs, in both layouts. It also checks that `SystemDefault` equals ClearTypeGridFit.
  - **Exclusions:** three records fail by one pixel where glyphs overlap (Segoe UI italic 12,
    Microsoft Sans Serif 12 and Tahoma regular 11 px), so those are left out.
- **Host:**
  - **Hints:** `GdipDrawString` draws ClearTypeGridFit, and `SystemDefault` when the host's first
    `GdipDrawString` used it. The host answers DEFAULT_QUALITY as ClearType too (decision 0117).
  - **Surfaces:** ClearType on a Graphics that isn't over a DC is a named error.
  - **Alpha:** written pixels get alpha 255.

## Next

- SystemDefault after another hint (mono for the rest of the process), AntiAlias and AntiAliasGridFit.
- Text on a Graphics over an image (`GdipGetImageGraphicsContext`).
- Wrapping, several lines, and text clipped by its layout rectangle.
- The widening rule and the default format's excess rule.
- The records that keep the basic rule (Segoe UI 13 px among them).

## Verification

Stage 529 compares four alignment kernels with the x86 CLR pixel for pixel in Edge, and all of
them match: nine alignments in fractional rectangles, mono and ClearType, both layouts, Segoe UI at
three sizes.

Stage 528 compares five line-fitting kernels with the x86 CLR pixel for pixel in Edge, and all of
them match: lines with several spaces in mono and ClearType, in Segoe UI (regular and bold, four
sizes), Tahoma and Microsoft Sans Serif.

Stage 527 compares three ClearType kernels with the x86 CLR pixel for pixel in Edge, and all of them
match: Segoe UI in three styles and five sizes with both hints, colors and the default format with
a clip, and the other faces with point sizes.

Stage 526 compares five kernels with the x86 CLR pixel for pixel in Edge, and all of them match:

- Segoe UI in three styles at five sizes, at fractional origins
- the default format
- Microsoft Sans Serif and Tahoma, including point sizes
- colors on a colored background, and clipping
- the named error for AntiAlias
