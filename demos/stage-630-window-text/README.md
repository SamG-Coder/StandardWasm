# Stage 630 · GDI text on a window surface

Run `npm run demo -- stage-630-window-text` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after building the compiler (or set `STANDARDWASM_COMPILER_PATH`).

Part of #329, [decision 0209](../../docs/decisions/0209-gdi-text-on-window-surfaces.md). GDI text drawn straight onto a shown window blends differently from text on a memory DC, which decision 0117 captured. Comctl32's EDIT redraws itself that way after every keystroke, and applications draw text on their own window DCs.

## Recorded on Windows

The fixture (`Fixture/WindowText.cs`) shows a borderless popup on a private `CreateDesktop` desktop, as in Stage 520. For each draw, it paints a background on the window's DC, then draws a string with `ExtTextOutW`. The background is either `FillRect` (alpha 0) or an opaque DIB section copied with `BitBlt` (alpha 0xFF). It reads the client area back through `GetDC` and `BitBlt`. Edge replays the 42 operations and compares every pixel, alpha included.

The draws cover:
- ClearType (`DEFAULT_QUALITY` and `CLEARTYPE_QUALITY`): black on white, on the button face, and white on the highlight blue
- coloured text on coloured backgrounds, where the cell's zero-coverage pixels change
- gray (`ANTIALIASED_QUALITY`, Segoe UI 16 px) and mono (`NONANTIALIASED_QUALITY`)
- all three modes over an opaque destination
- OPAQUE background mode, `ETO_OPAQUE` with `ETO_CLIPPED`, and a run of spaces

To re-record on Windows x86, run with `STANDARDWASM_RECORD_ORACLE=1`. `tools/GdiGlyphs` re-captures the window tables and re-checks the rules.

## What the recording fixed

- **Blending.** TRANSPARENT ClearType and gray text blends through the window tables (`gdi-glyphs.json` `blend.window`).
- **The cell.** That text touches its whole cell: the advance width by `tmHeight`, widened by a pixel on each side. A ClearType pixel at level 6 in all channels takes the exact text colour.
- **Alpha.** ClearType and gray text keep the destination's alpha. Mono text makes the pixels it changes opaque.
- **OPAQUE mode.** OPAQUE text blends as on a memory DC, against its filled cell.
