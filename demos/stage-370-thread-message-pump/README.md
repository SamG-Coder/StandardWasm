# Stage 370 · Thread message pump

Run `npm run demo -- stage-370-thread-message-pump` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after `npm test` has built the self-hosted compiler (or set `STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows (owner direction on #329). To re-record them on Windows x86 with the same hidden windows, run with `STANDARDWASM_RECORD_ORACLE=1`. The runner refuses a recording whose fixture sources have since changed.

The fixture declares the pump entries the way CsWin32 declares them for WinForms:
- `GetMessageW`, `TranslateMessage`, `DispatchMessageW`, `SendMessageW` and `PostQuitMessage`
- `HWND`, `BOOL`, `WPARAM`, `LPARAM` and `LRESULT` by value, `MSG*` taken from a native-frame local

None of these entries has a dedicated compiler binding. They lower through the typed native import table, using one-word values ([decision 0107](../../docs/decisions/0107-win32-value-words.md)), to `native:USER32.dll!<entry>`. The browser implementation is `demos/stage-74-executable-entry/user32-host.mjs`.

The Windows x86 CLR runs the same DLL against real user32. It uses two hidden popups of a registered class whose window procedure follows a fixed script:
- return a value
- send to the other window
- post during dispatch
- quit
- peek and dispatch inside the procedure, as a modal loop does
- send to itself with the plain-word declaration

Edge replays the 107 recorded operations on guest windows that run the same script, through the Stage 74 host, and compares every result, retrieved `MSG` and the procedure log. The comparison covers:
- **Retrieval order.** Window, thread and key posts come out in order. HWND (including child), thread-only (`-1`) and range filters apply. An invalid filter HWND returns -1 with `ERROR_INVALID_WINDOW_HANDLE` and a zeroed `MSG`.
- **TranslateMessage.** It returns 1 for every key message. `WM_KEYDOWN` and `WM_SYSKEYDOWN` post `WM_CHAR` and `WM_SYSCHAR` at the tail of the queue, with the key's `lParam`. A thread (null HWND) key message returns 0 and posts nothing. Stage 374 extends translation to the full US layout with the thread key state (Shift, Caps Lock, Ctrl, Alt).
- **DispatchMessageW and SendMessageW.**
  - Both call the procedure synchronously, and nested sends return through each level.
  - An invalid or null HWND returns 0, with error 1400 except for a dispatched thread message.
  - `SetLastError` clearing follows the declarations.
- **WM_QUIT.** `PostQuitMessage` sets a request, not a post. It is retrieved only when no posted message remains, regardless of the HWND and range filters. `PM_QS_PAINT` excludes it, `PM_NOREMOVE` keeps it, and the last exit code wins.
- **The managed loop.** `Pump()` is `Application.Run`'s `GetMessage`/`TranslateMessage`/`DispatchMessage` loop. It dispatches the posts and characters queued behind a window procedure's quit request, then returns at `WM_QUIT`.
- **SetActiveWindow** as WinForms declares it (no `SetLastError`) reaches the typed table. It returns the previous active window, leaves the last error at 0 when activation changes, and fails with `ERROR_INVALID_WINDOW_HANDLE`.
- **Waiting.** With an empty queue, `GetMessageW` is a JSPI suspending import (decision 0026). Windows wakes on a post from a second thread, and the browser wakes on a host-side post 30 ms later. The page must run tasks while the guest is suspended.

The browser also checks:
- `WindowFromPoint(POINT)` (a two-word struct by value) compiles to a typed user32 import ([decision 0164](../../docs/decisions/0164-by-value-native-structs.md)). It isn't run: its result depends on the desktop, and the host doesn't implement it yet.
- An unimplemented user32 entry (`LockWorkStation`) raises `EntryPointNotFoundException`.
- `SendMessageW(HWND_BROADCAST)` is a host diagnostic.

Managed window procedures called from `DispatchMessageW` and `SendMessageW` are covered by [Stage 421](../stage-421-managed-window-procedures/README.md) (decision 0130).

Not covered yet:
- Sent messages from other threads, `WM_TIMER` and TIMERPROC, and paint versus quit ordering.

[Microsoft Win32 documentation](https://learn.microsoft.com/en-us/windows/win32/winmsg/using-messages-and-message-queues)
