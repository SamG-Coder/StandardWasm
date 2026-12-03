# Stage 447 · Carets

Run `npm run demo -- stage-447-carets` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after building the compiler (or set `STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows (owner direction on #329). To re-record them on Windows x86 with the same hidden windows, run with `STANDARDWASM_RECORD_ORACLE=1`. The runner refuses a recording whose fixture sources have since changed.

WinForms' text controls call `ShowCaret` and `HideCaret`, and an edit control creates, moves and destroys its caret as it gains and loses focus. The fixture declares the seven caret entries with WinForms' CsWin32 shapes. It links the Stage 340 paint guest for `HWND`, `BOOL`, `BeginPaint` and `EndPaint`.

**Recorded.** The Windows x86 CLR runs 52 operations against three hidden popups that are never shown. A caret in a hidden window draws nothing, so the recording fixes the API's state, and Edge replays it through the Stage 74 host:
- **One caret per thread.** `CreateCaret` replaces it with a hidden caret and keeps the thread's caret position. A null or invalid HWND fails with `ERROR_INVALID_WINDOW_HANDLE`. Destroying the owner window destroys the caret.
- **ShowCaret and HideCaret** check the HWND (`ERROR_INVALID_WINDOW_HANDLE`), then that a caret exists (`ERROR_ACCESS_DENIED`), then that a non-null HWND owns it (FALSE, no error). `HideCaret` is cumulative. `ShowCaret` never takes the count below zero and still returns TRUE.
- **Without a caret,** `SetCaretPos` and `DestroyCaret` fail with `ERROR_ACCESS_DENIED`. `GetCaretPos` always succeeds and reports the last position, which `DestroyCaret` and `CreateCaret` keep. Positions are not clamped.
- **GetCaretBlinkTime** is 530 ms, Windows' default.

**Drawn, from Microsoft's documentation** ([decision 0147](../../docs/decisions/0147-message-waits-and-carets.md)). Edge checks this in a visible browser window:
- **The inversion.** The caret inverts its rectangle in the owner's client area while the hide count is zero. The inversion flips each pixel's colour and keeps its alpha, as measured for Stage 631: it is a `PATINVERT` `PatBlt` with a white brush through lane D's GDI host, on a window DC over the shared surface, so it is clipped to the client area and draws nothing in a hidden window. Lane D's presenter shows each change when that DC is released.
- **Blinking.** The caret blinks at `GetCaretBlinkTime`. `SetCaretPos` moves the inversion and restarts the blink.
- **Hiding.** `HideCaret` and `DestroyCaret` restore the pixels. `BeginPaint` hides the owner's caret until `EndPaint`.
- **Size.** A zero width or height is `SM_CXBORDER` or `SM_CYBORDER`.

Gray (`hBitmap` 1) and bitmap carets are a located diagnostic at `CreateCaret`, because only the solid caret is implemented. `SetCaretBlinkTime` changes a system setting and is not listed.

[Microsoft: Carets](https://learn.microsoft.com/en-us/windows/win32/menurc/carets)
