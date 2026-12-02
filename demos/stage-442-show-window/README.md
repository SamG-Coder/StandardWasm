# Stage 442 · ShowWindow and visibility

Run `npm run demo -- stage-442-show-window` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, with a self-hosted or natively built compiler (`STANDARDWASM_COMPILER_PATH`).

Part of #329 lane C (lane C3), [decision 0132](../../docs/decisions/0132-show-window.md). The host side is `window-show.mjs` in `demos/stage-74-executable-entry/`. It builds on Stage 441's activation.

The fixture declares `ShowWindow(HWND, SHOW_WINDOW_CMD)`, `IsWindowVisible`, `IsIconic`, `IsZoomed`, `GetActiveWindow`, `SetWindowPos` (with WinForms' `SET_WINDOW_POS_FLAGS`), `PeekMessageW` and `DefWindowProcW` with the CsWin32 shapes WinForms uses.

## Recorded on Windows

The Windows results are checked in as `oracle.json`, so a routine run opens no windows. To re-record on Windows x86, run with `STANDARDWASM_RECORD_ORACLE=1`. Every top-level window in the recording:
- is a tool window with `WS_EX_NOACTIVATE`, so it has no taskbar button
- sits at (-32000, -32000), entirely off every monitor

A window that becomes visible is therefore never on screen and has nothing to paint. Only non-activating commands are recorded. A background process activates as a background thread, which a focused page never is, so those sequences wouldn't carry over. Minimize and maximize aren't called, because a maximized window fills the monitor. Edge replays the 32 operations, every message included.

What the recording fixed:
- **Return value.** `ShowWindow` returns 24 when the window had `WS_VISIBLE` and 0 otherwise, and clears the last error. A NULL or invalid HWND fails with 1400.
- **Message order.** A change sends `WM_SHOWWINDOW(shown, 0)`. Under a hidden parent chain that's all: only the style changes, so a child shown inside a hidden parent shows up with the parent. Otherwise `WM_WINDOWPOSCHANGING` follows with these flags:
  - `SW_HIDE`: `0x97`
  - `SW_SHOWNA` on a top-level window: `0x53`
  - `SW_SHOWNOACTIVATE`, and `SW_SHOW`/`SW_SHOWNORMAL` on a child: `0x57`

  `WM_WINDOWPOSCHANGED` then repeats them with `SWP_NOCLIENTSIZE | SWP_NOCLIENTMOVE`.
- **First show.** An overlapped window's first show sends `WM_SIZE` and `WM_MOVE` after `WM_WINDOWPOSCHANGED`. Popups and children get them at creation.
- **Repeated commands.** A repeated `SW_SHOWNA` on a visible top-level window sends `WM_SHOWWINDOW` and `WM_WINDOWPOSCHANGING` only. Other repeated commands do nothing.
- **SetWindowPos.** `SetWindowPos` with `SWP_SHOWWINDOW`/`SWP_HIDEWINDOW` (as WinForms' `Control.SetVisibleCore` uses it) always sends `WM_WINDOWPOSCHANGING`. It sends `WM_WINDOWPOSCHANGED` only when visibility changes, adding `SWP_NOREDRAW` under a hidden parent chain.
- **Defaults.** `DefWindowProc(WM_SHOWWINDOW)` returns 0.

For `SW_SHOWNA`, two values depend on other applications' windows, so the replay compares them as "above" and without that bit:
- the insert-after HWND, which names the window that stays above
- `WM_WINDOWPOSCHANGED`'s `SWP_NOZORDER` bit

## Documented, not recorded

`SW_SHOW`, `SW_SHOWNORMAL`, `SW_RESTORE` and `SW_SHOWDEFAULT` on a hidden top-level window activate it. The recorded order nests the activation between the two `WINDOWPOS` messages, as Stage 441's sequence, with only `WM_WINDOWPOSCHANGING` for its own z-order move:
1. `WM_WINDOWPOSCHANGING` with `0x43`
2. the activation
3. `WM_WINDOWPOSCHANGED` with `0x1847`

A launch window that becomes visible on the screen is invalidated with an erase request, so the guest's next retrieval synthesizes `WM_PAINT`. A top-level window's show or hide is also reported to lane D's presenter as `show`/`hide` through the window-manager adapter (Stage 444). Edge checks all three on a shown 300×200 popup.

## Not covered yet

Each of these is an explicit host diagnostic until covered:
- minimize and maximize (`SW_MINIMIZE`, `SW_SHOWMINIMIZED`, `SW_SHOWMAXIMIZED`, `SW_SHOWMINNOACTIVE`, `SW_FORCEMINIMIZE`)
- hiding a window that holds the focus or the activation
- `SW_SHOWNOACTIVATE` on a visible top-level window, and an activating command on a visible inactive one
- a `WM_WINDOWPOSCHANGING` handler that changes a show or hide
- `SetWindowPos` that shows or hides and also moves, sizes or reorders

Windows erases a shown window during the SetWindowPos (`WM_ERASEBKGND`). The host erases when the window is painted, as `SWP_DEFERERASE` does. Since Stage 443, a window that appears on the screen gets `WM_NCPAINT` before `WM_WINDOWPOSCHANGED`.
