# Stage 443 · The non-client frame

Run `npm run demo -- stage-443-window-frame` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, with a self-hosted or natively built compiler (`STANDARDWASM_COMPILER_PATH`).

Part of #329 lane C (lane C3), [decision 0133](../../docs/decisions/0133-browser-window-frame.md). The host side is `window-frame.mjs` and the shared window surfaces in `window-surfaces.mjs`, in `demos/stage-74-executable-entry/`. Drawing goes through lane D's GDI host.

The fixture declares `GetSystemMetrics`, `AdjustWindowRectEx` and `DefWindowProcW` with the CsWin32 shapes WinForms uses.

## Recorded on Windows

The Windows results are checked in as `oracle.json`, so a routine run opens no windows. To re-record on Windows x86, run with `STANDARDWASM_RECORD_ORACLE=1`. The recording uses only hidden windows at (-32000, -32000), in a DPI-unaware process, so every value is at 96 DPI. Edge replays the 62 operations:
- **38 frame and control metrics.**
  - Caption: 23; frame: 4; padded border: 4; `SM_CXSIZE` 36.
  - Scroll bars: 17; icons: 32/16; menu: 20.
  - The minimum track size: 136×39.
  - The rest are in `window-frame.mjs`.
- **`AdjustWindowRectEx`** for five styles, with and without a menu: an 8-pixel border and a 31-pixel top for every captioned style, plus 20 for a menu.
- **`DefWindowProc(WM_NCCALCSIZE, TRUE)`**: the client is the proposed rectangle inset by 8, 31, 8 and 8, and the result is 0.
- **`DefWindowProc(WM_NCHITTEST)`** at 147,320 points:
  - a dense grid over five styles: `WS_OVERLAPPEDWINDOW`, a fixed caption with a system menu, a tool window, a sizable window with only a minimize box, and WinForms' `FixedDialog` (`WS_EX_DLGMODALFRAME`)
  - every row of a fixed frame at three heights

  The host encodes the zones from the window's edges, so they hold at any size. They include:
  - Windows' one-pixel asymmetries
  - the first caption row resizing the top
  - the tool window's narrowing corner
  - a fixed frame's padded border, which starts at row 123 whatever the height
  - the first hit test of a captioned window with a system menu (but not a tool window) sending `WM_GETICON` three times
- **`WM_SYSCOMMAND(SC_CLOSE)`** sends `WM_CLOSE`, whose default destroys the window (`WM_UAHDESTROYWINDOW`, `WM_DESTROY`, `WM_NCDESTROY`).

These hidden windows hit-test with Windows' classic caption layout: a 19-wide system menu box and 34-wide close and maximize boxes, with minimize 2 pixels to their left. The browser-drawn frame uses the same layout, so what the guest hit-tests is what the page shows.

## Documented design, not recorded

Windows 11 composes the frame in DWM, outside any surface a hidden or off-screen window can be captured from, so its pixels are not recorded. `DefWindowProc(WM_NCPAINT)` and `DefWindowProc(WM_NCACTIVATE)` draw the frame of a visible framed window through lane D's GDI host, into the same window surface the client DCs use:
- a 1-pixel `COLOR_ACTIVEBORDER`/`COLOR_INACTIVEBORDER` border inside the 7-pixel resize margin, which is left undrawn
- a `COLOR_WINDOW` caption
- the title in Segoe UI 9 pt, `COLOR_CAPTIONTEXT` or `COLOR_GRAYTEXT` when inactive
- 10-pixel minimize, maximize and close glyphs in the recorded boxes

Edge paints a shown 300×200 `WS_OVERLAPPEDWINDOW` both inactive and active, and checks the border, margin, caption, title and glyph pixels. It writes `artifacts/stage-443-window-frame/frame.png`.

Showing a window on the screen now sends `WM_NCPAINT` before `WM_WINDOWPOSCHANGED`, in Windows' order (Stage 442).

## Not covered yet

Each of these is an explicit host diagnostic until covered:
- Clicks and drags on the frame: `WM_NCLBUTTONDOWN` and the other non-client mouse defaults, which Windows runs as modal tracking loops. Caption drag, resizing, and pressing minimize, maximize or close all start here.
- Other `WM_SYSCOMMAND` commands (minimize, maximize, restore, move, size, keyboard menu).
- `WM_CONTEXTMENU` on a window with a system menu.
- Frames of child windows, fixed tool windows, and extended styles outside the recorded ones.
- Any DPI other than 96.

The window icon isn't drawn, because no `WM_SETICON` is accepted yet. Caption buttons have no hover or pressed look.
