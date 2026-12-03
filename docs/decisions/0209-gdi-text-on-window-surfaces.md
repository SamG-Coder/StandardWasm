# 0209 · GDI text on window surfaces

Status: accepted for #329 (Claude, lane C3b, taking over lane D's text work at the owner's direction). Number assigned by the coordinator. It extends decision 0117, whose model and tool stay lane D's. Stages 630 and 521 are the evidence.

## Problem

Decision 0117 captured how GDI blends text on a memory DC. On Windows, GDI text drawn straight onto a shown window, through `GetDC` or `BeginPaint`, comes out differently, on the same background:
- the ClearType levels of black on white are 57 and 143, not 58 and 144
- the pixels keep their alpha

That blocked a shown TextBox. Comctl32's EDIT redraws itself onto the window after every keystroke, and #563 left that redraw a named error.

## Findings

These were probed on Windows 11 x86 with a borderless popup shown on a private `CreateDesktop` desktop. `tools/GdiGlyphs` now re-checks every point whenever it captures.

1. **Blend tables.** ClearType and gray text on a window blend through other gamma tables. A window's gray blend is not a function of (text − destination), as a memory DC's is. Each is captured as a full (level, text, destination) table.
2. **The text cell.** ClearType and gray text on a window touch the whole text cell, as well as every covered pixel. The cell is the run's advance width by `tmHeight`, widened by one pixel on each side, as an OPAQUE cell is for ClearType. Zero-coverage pixels go through level 0 of the table, which is not the identity for ClearType. On a white background it is invisible: black text over white at level 0 stays 255.
3. **The three kinds.** A ClearType pixel at level 6 in all channels still takes the exact text colour.
4. **Alpha.**
   - ClearType and gray text keep each pixel's alpha byte, so an opaque destination stays opaque.
   - Mono text makes the pixels it changes opaque (0xFF).
   - A memory DC writes alpha 0 into every touched pixel (decision 0117).
5. **Mono pixels.** Mono text has the same pixels on a window as on a memory DC.
6. **OPAQUE background mode.** On a window, text in OPAQUE background mode blends as on a memory DC, against the cell it fills (Stage 630), as if the cell were composed off the window. `ETO_OPAQUE` with TRANSPARENT text keeps the window blend.
7. **Comctl32's buffered paints.** Comctl32 controls paint `WM_PAINT` through a buffer, so their text blends as on a memory DC. Stage 520's label and Stage 521's TextBox record it.
8. **EDIT's two immediate redraws.**
   - After a change, the edit draws straight onto the window. Its text uses the window blend over the opaque theme fill, which stays opaque.
   - On `WM_SETFOCUS`, the edit draws through a buffer. Every pixel of that redraw has alpha 0, with a plain brush fill behind the text, and only the line's rectangle is copied.

## Decision

- **`tools/GdiGlyphs`.** It stays lane D's tool and keeps its memory-DC capture byte for byte. It now also:
  - captures both tables on a window shown on a private desktop, never switched to
  - checks findings 2 to 5
  - writes `blend.window` (`gray` and `clearType`, deflated, full tables) into `gdi-glyphs.json`
- **`gdi-glyphs.mjs`** decodes the window tables (`blendWindowChannel`).
- **`gdi-host.mjs` window path.** `drawGlyphRun` takes the window path (`windowGlyphRun`) for TRANSPARENT text on every DC that isn't a memory DC. OPAQUE text and memory DCs are unchanged.
- **`system-classes.mjs` buffered paint.** `paintWindow` draws BUTTON, STATIC and EDIT `WM_PAINT` into a 32-bpp memory buffer and copies it onto the paint DC (`drawBuffered`).
- **`edit-class.mjs` redraws.** The edit redraws straight onto the window after a change. On `WM_SETFOCUS` it redraws through the buffer, with a plain fill, copying only the line's rectangle. It also places each character after kerning pairs: a pair shortens its first character's advance.

## Not covered

- **GDI+ `DrawString`.** It remains decision 0205's named error. The reference form doesn't need it: `ApplicationConfiguration.Initialize()` turns compatible text rendering off, so its labels and button draw GDI text through `TextRenderer`.
- **Blending on a window surface at other DPIs** is unmeasured.

## Evidence

- **Stage 630:** GDI text drawn on a shown window, compared pixel by pixel with the Windows recording. It covers the three quality modes, coloured text and backgrounds, OPAQUE cells, clipping, and an opaque destination.
- **Stage 521:** a shown TextBox's redraws after `EM_REPLACESEL`, after typing, and on focus.
- **Earlier stages:** Stages 380–387, 420, 442–448, 494, 497–499, 520, 74 and 401 still pass.
