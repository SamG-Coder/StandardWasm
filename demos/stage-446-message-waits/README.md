# Stage 446 · Message waits

Run `npm run demo -- stage-446-message-waits` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after building the compiler (or set `STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows (owner direction on #329). To re-record them on Windows x86 with the same hidden windows, run with `STANDARDWASM_RECORD_ORACLE=1`. The runner refuses a recording whose fixture sources have since changed.

WinForms waits for messages in two places. `ComponentManager.FPushMessageLoop` calls `WaitMessage` once `PeekMessage(PM_NOREMOVE)` finds nothing, and `Control.WaitForWaitHandle` calls `MsgWaitForMultipleObjectsEx`. The fixture declares both with WinForms' CsWin32 shapes, plus `GetQueueStatus`, which shows the queue state both waits depend on. Kernel events come from `CreateEventExW`, the entry CoreLib uses, so the launch's kernel32 handle table owns them. Timers come from Stage 372, and posts and peeks from Stages 326 and 370.

The Windows x86 CLR runs 107 operations against two hidden popups that are never shown. Every wait is bounded by input that is already new, a finite timeout, or a 100 ms timer, so a recording can't block. `waited` records whether a call blocked for 50 ms or more. Edge replays the operations through the Stage 74 host, and the waits that block suspend the guest through JSPI ([decision 0026](../../docs/decisions/0026-modal-message-loops.md)). The comparison covers:
- **New input.** A message is new until a call checks the queue. `GetQueueStatus` returns the types in the queue (high word) and the new types (low word), and clears the new bits it is asked about. `PeekMessage` and `GetMessage` clear every new bit, even when their HWND, range or `PM_QS_*` filter excludes the message. The exception is `QS_ALLPOSTMESSAGE`, which only an unfiltered call clears. `WaitMessage` and `MsgWaitForMultipleObjectsEx` clear nothing.
- **Reporting.** `GetQueueStatus` doesn't report `QS_ALLPOSTMESSAGE` when `QS_POSTMESSAGE` is also asked for.
- **Timers.** A timer becomes new when it comes due, and again after each `PM_REMOVE` re-arms it. A wake mask of `QS_POSTMESSAGE` alone doesn't include timers. A `PM_QS_HOTKEY` peek filter returns posted messages and timers, as `PM_QS_POSTMESSAGE` does.
- **WinForms' idle wait.** After `PeekMessage(PM_NOREMOVE)` has seen a post, `WaitMessage` waits for the next new input (a timer here).
- **MsgWaitForMultipleObjectsEx.**
  - A count above 63 fails with `ERROR_INVALID_PARAMETER`.
  - Without `MWMO_WAITALL`, new input of the mask's types (or, with `MWMO_INPUTAVAILABLE`, any queued input) wins over every signaled handle and returns `WAIT_OBJECT_0 + count`. Handles are validated only after that (`ERROR_INVALID_HANDLE`). Otherwise the first signaled handle wins, and an auto-reset event resets.
  - With `MWMO_WAITALL`, the wait ends only when every handle is signaled and the input condition holds, and returns `WAIT_OBJECT_0`.
  - Unknown mask and flag bits are ignored. `MWMO_ALERTABLE` changes nothing.
- **Timeouts.** A finite timeout returns `WAIT_TIMEOUT` after waiting.

Not recorded, and implemented from Microsoft's documentation ([decision 0147](../../docs/decisions/0147-message-waits-and-carets.md)):
- **Hardware input.** Keyboard and mouse input from the browser sets `QS_KEY`, `QS_MOUSEMOVE` or `QS_MOUSEBUTTON` like a post. Recording it would need real desktop input.
- **Paint.** `QS_PAINT` becomes new when an update region appears, which needs a shown window to record.
- **Browser activation.** A browser activation change counts as `QS_SENDMESSAGE`.
- **Hopeless waits.** A wait that only a handle could end, with an `INFINITE` timeout, is a located diagnostic: no managed code runs while the launch's only thread waits.

`MsgWaitForMultipleObjects` (without `Ex`) is not reached by WinForms and is not listed. Calling it raises `EntryPointNotFoundException`.

[Microsoft: GetQueueStatus](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getqueuestatus) · [MsgWaitForMultipleObjectsEx](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-msgwaitformultipleobjectsex) · [WaitMessage](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-waitmessage)
