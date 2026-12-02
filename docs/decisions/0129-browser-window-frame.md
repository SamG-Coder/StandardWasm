# 0129 · The browser-drawn window frame

Status: proposed by lane C3 of #329, Stage 443. It builds on decisions 0116 (window DCs from lane D's GDI
host), 0126 (mouse input) and 0128 (ShowWindow).

## Problem

A WinForms `Form` is a captioned top-level window. Windows gives it a non-client frame:
- metrics and `AdjustWindowRectEx` that WinForms' layout reads
- `WM_NCCALCSIZE` and `WM_NCHITTEST` answers that decide where the client is and what a click means
- caption, border and caption buttons that DWM draws

A page has none of it.

## Decision

1. **Recorded geometry.** Stage 443 records the frame metrics, `AdjustWindowRectEx`, `WM_NCCALCSIZE`,
   and `WM_NCHITTEST` at 147,320 points across five styles and three heights, from hidden windows in
   a DPI-unaware process. `window-frame.mjs` encodes the hit-test zones from the window's edges and
   reproduces every recorded point. `system-metrics.mjs` carries the metrics.
2. **The browser draws the frame in that geometry.** DWM's pixels can't be captured from a hidden or
   off-screen window. The host draws a documented design on `DefWindowProc(WM_NCPAINT)` and
   `WM_NCACTIVATE`, through lane D's GDI host:
   - system-color border and caption
   - the title in Segoe UI 9 pt
   - glyphs in the recorded boxes

   The frame shares one set of window surfaces per launch (`sharedWindowSurfaces`) with the client
   DCs, so the presenter shows both. The resize margin is left undrawn for the presenter to treat as
   transparent.
3. **Order.** A window that appears on the screen gets `WM_NCPAINT` before `WM_WINDOWPOSCHANGED`.
4. **Commands.** `WM_SYSCOMMAND(SC_CLOSE)` sends `WM_CLOSE`, and `DefWindowProc(WM_CLOSE)` destroys the
   window, as recorded.

## Deviations and diagnostics

- Hidden windows hit-test with the classic caption layout (34-pixel boxes), where a shown Windows 11
  window shows DWM's wider buttons. The host draws and hit-tests the recorded layout, so the two
  always agree.
- Not drawn yet: the window icon, and button hover or pressed states.
- Diagnostics until covered:
  - non-client clicks and drags (Windows' modal tracking loops for move, size and the caption buttons)
  - other system commands
  - unrecorded frame styles and DPIs
