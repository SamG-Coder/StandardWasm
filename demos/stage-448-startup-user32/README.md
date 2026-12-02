# Stage 448 · Startup user32 entries

Run `npm run demo -- stage-448-startup-user32` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after building the compiler (or set `STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows (owner direction on #329). To re-record them on Windows x86 with the same hidden windows, run with `STANDARDWASM_RECORD_ORACLE=1`. The runner refuses a recording whose fixture sources have since changed.

Stage 401 recorded the Win32 entries the unchanged reference app binds before its first `Application.Idle`. This stage answers the twelve user32 entries from that list that no browser host answered. The fixture declares them with WinForms' CsWin32 shapes.

The Windows x86 CLR runs 725 operations against windows that are never shown: popup A, a hidden `WS_OVERLAPPEDWINDOW` window F, and popup P with three hidden children. Edge replays every operation against JavaScript windows with the same styles, rectangles and titles. Their procedures pass the text messages to the host's default text procedure, as the oracle's procedure passes them to `DefWindowProcW`. The comparison covers:

- **DPI.**
  - `GetDpiForSystem` returns 96 in the DPI-unaware process.
  - `Get/SetThreadDpiHostingBehavior`: `DEFAULT` and `MIXED`, with previous values returned. Any other value fails with `ERROR_INVALID_PARAMETER` and returns `DPI_HOSTING_BEHAVIOR_INVALID`.
  - `GetSystemMetricsForDpi`: 63 indices at 72, 96, 120, 144, 168, 192, 240 and 288 DPI. A zero DPI and invalid indices fail with `ERROR_INVALID_PARAMETER`. `SM_REMOTESESSION` is 0.
- **Window text.**
  - `SetWindowTextW` sends `WM_SETTEXT`, including NULL and empty text, non-BMP characters and 300 units.
  - `GetWindowTextLengthW` sends `WM_GETTEXTLENGTH`.
  - `GetWindowTextW` sends `WM_GETTEXT`, also for a negative maximum, and truncates to `maximum - 1` units plus a zero. A zero maximum sends nothing.
  - On an invalid HWND, `GetWindowTextW` writes a zero, and `SetWindowTextW` returns 1 with `ERROR_INVALID_WINDOW_HANDLE`.
- **GetWindow.**
  - Children are in creation order.
  - Top-level siblings follow the z-order, newest first.
  - `GW_OWNER` and `GW_ENABLEDPOPUP` are NULL.
  - A bad command fails with `ERROR_INVALID_GW_COMMAND`. A null or invalid HWND fails with `ERROR_INVALID_WINDOW_HANDLE`.
- **GetWindowPlacement.** The `length` field is ignored. The result is `SW_SHOWNORMAL`, (-1, -1) for both points, and the window rectangle (a child's in its parent's client coordinates).
- **The system menu.**
  - `GetSystemMenu` returns NULL without `WS_SYSMENU`. Otherwise it returns one copy per window until it is reverted, and a new handle after that.
  - The copy holds Restore, Move, Size, Minimize, Maximize, a separator (ID 0, grayed and disabled) and Close.
  - `EnableMenuItem` returns the previous `MF_GRAYED | MF_DISABLED` state: by command (first match, so ID 0 is the separator) or by position. A missing item returns -1. An invalid menu returns -1 with `ERROR_INVALID_MENU_HANDLE`.
- **GetKeyboardLayout.** It returns `0x04090409` for thread 0 and the current thread, which is the US layout the Stage 374 host translates with. Another thread returns NULL.

Edge also checks what the hidden recording can't show ([Microsoft's documentation](https://learn.microsoft.com/en-us/windows/win32/api/winuser/)):
- **DPI awareness.** Once the process is DPI aware, `GetDpiForSystem` returns the display's `LOGPIXELSX`.
- **Caption.** `WM_SETTEXT` repaints a shown frame's caption.
- **Close box.** Graying `SC_CLOSE` grays the close box, and re-enabling it restores the box.

While `SC_CLOSE` is grayed, the host also ignores a press on the close box and a double click on the system-menu icon. This runner doesn't exercise that.

Not modeled, as located diagnostics:
- **Placement states.** Minimized and maximized placement.
- **Message-only siblings.** `GetWindow` among message-only windows.
- **DPI coverage.** `GetSystemMetricsForDpi` at an unrecorded DPI or for a machine metric (screen and monitor sizes, boot and session state).
- **The menu itself.** Opening the system menu.

Owned windows don't exist yet, because the host's `CreateWindowExW` rejects owners. On Windows, the top-level sibling chain continues into other applications' windows. The browser page has none, so it ends at the launch's own: 2 recorded results differ for that reason, and the runner counts them.
