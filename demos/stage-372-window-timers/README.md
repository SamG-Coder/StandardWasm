# Stage 372 · Window and thread timers

Run `npm run demo -- stage-372-window-timers` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after `npm test` has built the self-hosted compiler (or set `STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows (owner direction on #329). To re-record them on Windows x86 with the same hidden windows, run with `STANDARDWASM_RECORD_ORACLE=1`. The runner refuses a recording whose fixture sources have since changed.

The fixture declares `SetTimer` and `KillTimer` exactly as WinForms' CsWin32 code does. `SetTimer` takes `HWND`, `nuint`, `uint` and a `delegate* unmanaged[Stdcall]<HWND, uint, nuint, uint, void>` TIMERPROC, and WinForms passes null for the TIMERPROC. Both lower through the typed native import table ([decision 0107](../../docs/decisions/0107-win32-value-words.md)). The function pointer crosses as its i32 slot, and the host diagnoses a non-null TIMERPROC. Messages are retrieved and dispatched with the Stage 370 pump fixture.

The Windows x86 CLR runs the same DLL against two hidden popups and a thread timer. Timers use 100 ms periods and the replay sleeps 250 ms between rounds. Each result is determined by ordering and coalescing, and the operations between sleeps have a full period of headroom, so a slow browser replay gives the same results. Edge replays the 43 recorded operations through the Stage 74 host. The comparison covers:
- **Return values.** `SetTimer` returns the ID for a window timer, 1 for window timer ID 0, a system ID for a thread timer, and 0 with `ERROR_INVALID_WINDOW_HANDLE` for an invalid HWND. `KillTimer` returns 0 for an unknown timer without setting an error, and 0 with `ERROR_INVALID_WINDOW_HANDLE` for an invalid HWND.
- **Priority and order.** `WM_TIMER` comes after posted messages. Ready timers come out newest first, with `lParam` 0.
- **Coalescing and re-arming.** Several elapsed periods give one `WM_TIMER`. `PM_NOREMOVE` leaves the timer ready, and `PM_REMOVE` re-arms it one period later. Re-setting an existing ID replaces its period, and a killed timer stops.
- **Filters.**
  - An HWND filter returns that window's timers.
  - A thread timer is not returned for the thread-only (`-1`) filter.
  - A range that excludes `WM_TIMER` returns nothing.
  - `PM_QS_POSTMESSAGE` and `PM_QS_TIMER` both admit timers.
- **Waiting.** With only a timer pending, `GetMessageW` suspends (JSPI, decision 0026) until the timer is due, then returns its `WM_TIMER`.
- **Dispatch.** `DispatchMessageW` delivers `WM_TIMER` to the window procedure and returns its result.

TIMERPROC callbacks need retained callback tokens (decision 0098) and are an explicit host diagnostic, as is dispatching a `WM_TIMER` whose `lParam` names one. Paint-versus-timer ordering is covered with painting.

[Microsoft Win32 documentation](https://learn.microsoft.com/en-us/windows/win32/winmsg/using-timers)
