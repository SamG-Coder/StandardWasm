# Stage 440 · Mouse input, capture and cursors

Run `npm run demo -- stage-440-mouse-input` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, with a self-hosted or natively built compiler (`STANDARDWASM_COMPILER_PATH`).

Part of #329 lane C (lane C3), [decision 0126](../../docs/decisions/0126-browser-mouse-input.md). The host side is `mouse-input.mjs`, `window-cursor.mjs` and `system-metrics.mjs` in `demos/stage-74-executable-entry/`.

The fixture declares these user32 entries with WinForms' CsWin32 shapes, so they lower through the typed native import table ([decision 0107](../../docs/decisions/0107-win32-value-words.md)): `SetCapture`, `GetCapture`, `ReleaseCapture`, `TrackMouseEvent(TRACKMOUSEEVENT*)`, `ClientToScreen`, `ScreenToClient`, `MapWindowPoints`, `GetCursorPos`, `GetMessagePos`, `LoadCursorW(HINSTANCE, PCWSTR)`, `SetCursor`, `GetCursor`, `GetSystemMetrics`, `GetDoubleClickTime`, `SystemParametersInfoW` and `DefWindowProcW`.

## Recorded on Windows

The Windows results are checked in as `oracle.json`, so a routine run opens no windows. To re-record on Windows x86, run with `STANDARDWASM_RECORD_ORACLE=1`. The recording uses only hidden windows at (-32000, -32000): a popup `A`, its children `C` (I-beam class cursor, `CS_DBLCLKS`) and `D` (disabled), and a hidden `WS_OVERLAPPEDWINDOW` `F`. Nothing is shown, nothing is under the real pointer, and no input is synthesized. Edge replays the 184 operations.

What the recording fixed, beyond the documented contracts:
- **Capture.** `SetCapture` returns the previous capture and clears the last error. The losing window gets `WM_CAPTURECHANGED` with the new capture in `lParam`, even when the same window captures again. `SetCapture(NULL)` releases like `ReleaseCapture`. A disabled window can capture. An invalid HWND fails with 1400 and keeps the capture.
- **TrackMouseEvent.** A `cbSize` other than 16 fails with 87, and a NULL or invalid window fails with 1400. When the pointer is not over the window, `TME_LEAVE` posts `WM_MOUSELEAVE` at once (`WM_NCMOUSELEAVE` with `TME_NONCLIENT`), and `TME_HOVER` is dropped, so `TME_QUERY` then reports nothing tracked. Success clears the last error, `TME_QUERY` included.
- **Cursors.** `LoadCursorW(NULL, IDC_*)` returns one shared handle per ordinal. `IDC_SIZE` and `IDC_ICON` return NULL with no error, and unknown ordinals return NULL with 1814. `SetCursor` returns the previous cursor. An invalid handle fails with 1402 and leaves the cursor unchanged.
- **WM_SETCURSOR.** The sizing hit codes set their sizing cursor and return TRUE without asking the parent. Otherwise a child asks its parent first. `HTCLIENT` then sets the class cursor if there is one (a top-level window without one keeps the current cursor), every other code sets the arrow, and the result is FALSE.
- **WM_NCHITTEST.** The first hit test of a window with a caption and a system menu sends `WM_GETICON` for `ICON_SMALL2`, `ICON_SMALL` and `ICON_BIG`, and later ones do not.
- **Other mouse messages.** `WM_MOUSEWHEEL`, `WM_MOUSEHWHEEL`, `WM_MOUSEACTIVATE` and `WM_CONTEXTMENU` bubble from a child to its parent. `WM_RBUTTONUP` sends `WM_CONTEXTMENU` with screen coordinates. A left press on `HTCAPTION` answers `MA_NOACTIVATE`.
- **Coordinates.** `ClientToScreen` and `ScreenToClient` fail with 1400 for NULL. `MapWindowPoints` returns the offsets packed into 16-bit words and clears the last error.
- **Metrics.** `SM_CXDOUBLECLK`/`SM_CYDOUBLECLK` 4, `SM_CXDRAG`/`SM_CYDRAG` 4, `GetDoubleClickTime` 500, hover 400 ms in 4×4, 3 wheel lines and characters, and wheel routing `MOUSEWHEEL_ROUTING_MOUSE_POS`. The host reports this one profile, because a page cannot read the user's Windows mouse settings.

## Documented, not recorded

How browser input reaches a window can't be recorded without real input on a shown window, which the owner's direction rules out. A second launch in Edge puts a shown 300×200 popup `P` at the screen origin with children `B` (I-beam, `CS_DBLCLKS`), `H` (disabled) and `T` (answers `HTTRANSPARENT`). Playwright drives real pointer and wheel input on the page element that stands for the screen. Each step is checked against Microsoft's documented rules (decision 0126), 15 sequences in all:
- Hit testing sends `WM_NCHITTEST` to the deepest enabled, visible window. A disabled child is skipped, and `HTTRANSPARENT` passes the point to the parent.
- A press in an inactive top-level window sends `WM_MOUSEACTIVATE` first, which bubbles and activates `P`. Every uncaptured message then sends `WM_SETCURSOR` with the hit code and the message, and the page's CSS cursor follows (the I-beam stays over `P`, which has no class cursor).
- Client messages carry client coordinates and the `MK_*` state. A double click needs `CS_DBLCLKS` (`B` gets `WM_LBUTTONDBLCLK`, `P` gets two presses).
- A right click in `B` sends `WM_CONTEXTMENU`, which bubbles to `P`.
- With capture, a move outside `B` goes to `B` in client coordinates without hit testing. `ReleaseCapture` sends `WM_CAPTURECHANGED`.
- The wheel goes to the window under the pointer, with screen coordinates and -120 per 100 CSS pixels downward, and bubbles to `P`.
- Unretrieved moves coalesce, and `GetCursorPos` and `GetMessagePos` report the pointer.
- `TME_LEAVE` posts `WM_MOUSELEAVE` when the pointer leaves `B` or the page element, and `TME_HOVER` posts `WM_MOUSEHOVER` after the hover time.

## Not covered yet

Each of these is an explicit host diagnostic until covered:
- Non-client hit testing and the `WM_NC*` defaults of a framed window. That's Stage 443, the browser-drawn frame.
- Overlapping top-level windows or overlapping sibling children. They need z-order (Stage 442).
- Mouse input over a disabled top-level window, and `HTERROR`.
- `WM_XBUTTON*` defaults (`WM_APPCOMMAND`).
- Resource and named cursors from `LoadCursorW` with a module, and `SetCursorPos`. Created cursors (lane D2's icon host) are shown as CSS image cursors at their hotspot, and a cursor with inverting pixels is reported to `onUnsupported`.
- A second simultaneous `TrackMouseEvent` window.
- Right-to-left mirrored coordinate mapping.
