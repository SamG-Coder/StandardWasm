# Stage 371 · Window geometry and destruction

Run `npm run demo -- stage-371-window-geometry` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after `npm test` has built the self-hosted compiler (or set `STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows (owner direction on #329). To re-record them on Windows x86 with the same hidden windows, run with `STANDARDWASM_RECORD_ORACLE=1`. The runner refuses a recording whose fixture sources have since changed.

The fixture calls `SetWindowPos`, `MoveWindow`, `GetParent`, `DestroyWindow`, `GetWindowRect`, `GetClientRect` and `DefWindowProcW` with the CsWin32 shapes:
- `HWND`, `BOOL`, `WPARAM`, `LPARAM` and `LRESULT` by value
- `SET_WINDOW_POS_FLAGS` as an enum
- `RECT*` taken from a native-frame local

The new entries lower through the typed native import table ([decision 0107](../../docs/decisions/0107-win32-value-words.md)). The browser implementation is `demos/stage-74-executable-entry/window-geometry.mjs`.

The Windows x86 CLR runs the same DLL against a hidden popup `A` with children `C`, `D` and `F` and a grandchild `E`. Each window procedure logs every message it receives, with the `WINDOWPOS` and `NCCALCSIZE_PARAMS` fields it points to, then passes the message to the fixture's `DefWindowProcW`. Edge registers guest windows with the recorded initial geometry and the same procedure, then replays the 33 recorded operations. It compares every result, last error, rectangle and message.

What the comparison fixes:
- **Message order.** `WM_WINDOWPOSCHANGING` always comes first. When nothing changes, nothing else is sent. `WM_NCCALCSIZE(TRUE)` is sent only when the size changes, and `WM_WINDOWPOSCHANGED` when the position or size changes. `DefWindowProcW` answers `WM_WINDOWPOSCHANGED` with `WM_MOVE` unless `SWP_NOCLIENTMOVE`, then `WM_SIZE` unless `SWP_NOCLIENTSIZE`.
- **Flags Windows adds.** `WM_WINDOWPOSCHANGED` gains `SWP_NOREDRAW` for a hidden window. It gains `SWP_NOSIZE | SWP_NOCLIENTSIZE` when the size is unchanged and `SWP_NOMOVE | SWP_NOCLIENTMOVE` when the position is unchanged. `MoveWindow` sends `SWP_NOZORDER | SWP_NOACTIVATE`, plus `SWP_NOREDRAW` without repaint.
- **Coordinates.**
  - Child positions and the `WM_NCCALCSIZE` rectangles are in the parent's client coordinates, while `GetWindowRect` reports screen coordinates.
  - Moving a parent moves its descendants on screen.
  - A negative extent becomes zero from `WM_WINDOWPOSCHANGING` on.
  - `WM_MOVE` and `WM_SIZE` carry the client origin and size.
- **GetParent.** A child returns its parent. An unowned popup returns 0 with no error, and a destroyed window returns 0 with `ERROR_INVALID_WINDOW_HANDLE`.
- **DestroyWindow.** The target receives `WM_UAHDESTROYWINDOW`, then its immediate parent (only) receives `WM_PARENTNOTIFY(WM_DESTROY | id << 16, hwnd)`. `WM_DESTROY` goes down the tree, then `WM_NCDESTROY` children first, with siblings in creation order. Invalid handles fail with `ERROR_INVALID_WINDOW_HANDLE`.

The host supports hidden borderless popups and children. Visible or framed windows, z-order changes, activation, `SWP_SHOWWINDOW`/`SWP_HIDEWINDOW`/`SWP_FRAMECHANGED`/`SWP_NOSENDCHANGING`, and owned popups are explicit host diagnostics until later stages cover them. Child creation through `CreateWindowExW` is separate work. Here the guest windows are registered by the host.

[Microsoft Win32 documentation](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos)
