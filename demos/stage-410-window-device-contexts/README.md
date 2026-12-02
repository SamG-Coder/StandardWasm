# Stage 410 · Window device contexts through the GDI host

Run `npm run demo -- stage-410-window-device-contexts` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, with a self-hosted or natively built compiler (`STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows. To re-record on Windows x86 (a hidden popup and its hidden child, never shown), run with `STANDARDWASM_RECORD_ORACLE=1`.

This stage checks lane C's half of the window-DC handoff in [decision 0116](../../docs/decisions/0116-gdi-drawing-backend.md):
- USER32 `GetDC`, `ReleaseDC`, `BeginPaint` and `EndPaint` no longer mint opaque handles. They call lane D's `gdi.acquireWindowDC`/`releaseWindowDC`, so the HDC is a real GDI DC that `GetClipBox`, `FillRect` and `GetPixel` work on.
- `window-surfaces.mjs` resolves each window into the three handoff values:
  - **surface:** the backing surface of its top-level window, sized to the window rectangle
  - **origin:** the client origin within that surface
  - **visible:** the visible region. It's empty for a window that isn't visible through its ancestors, the client area for `GetDC`, and the update region for `BeginPaint`. `GetDC(NULL)` is the screen.

Edge replays the 6 recorded hidden-window results:
- `InvalidateRect` returns TRUE, but a hidden window stays clean (also for a parent with children).
- The paint DC and `GetDC` report `NULLREGION` with an empty box, and `rcPaint` is empty with `fErase` 0.
- `FillRect` succeeds without drawing, and `GetPixel` returns `CLR_INVALID`.
- A released DC fails `ReleaseDC` again and `GetClipBox` reports `ERROR`.
- `GetDC(NULL)` is a `SIMPLEREGION` the size of the screen.
- An invalid HWND gets no DC.

A host-only visible popup then checks the documented visible case:
- The paint DC's clip and `rcPaint` are the invalidated area.
- A `COLOR_WINDOW + 1` fill lands inside it (white).
- `GetPixel` outside the clip is `CLR_INVALID`.
- `fErase` stays set when `WM_ERASEBKGND` returns 0.
- `GetDC` covers the whole client.

Not covered yet:
- `WS_CLIPCHILDREN` with visible children, and sibling clipping, need z-order and are host diagnostics.
- DefWindowProc's `WM_ERASEBKGND` fill with the class brush (`fillRectWithBrush`) is not wired yet.
- Lane D's presenter will show the surfaces; `display-context.mjs` exposes `windowSurface(hwnd)` for it.
