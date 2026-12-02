# Stage 441 · Activation, keyboard focus and the foreground

Run `npm run demo -- stage-441-focus-activation` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, with a self-hosted or natively built compiler (`STANDARDWASM_COMPILER_PATH`).

Part of #329 lane C (lane C3), [decision 0131](../../docs/decisions/0131-window-activation-sequence.md). The host side is `window-state.mjs` (`activate`, `changeFocus`, the z-order) and `window-activation.mjs` in `demos/stage-74-executable-entry/`.

The fixture declares these user32 entries with WinForms' CsWin32 shapes: `SetActiveWindow`, `GetActiveWindow`, `SetFocus`, `GetFocus`, `GetForegroundWindow`, `SetForegroundWindow`, `EnableWindow`, `IsWindowEnabled`, `DestroyWindow`, `PeekMessageW`, `DispatchMessageW` and `DefWindowProcW`. `SetActiveWindow`, `SetFocus` and `EnableWindow` lower to their existing dedicated win32 bindings. The rest are typed registry entries. Both paths share the window state.

## Recorded on Windows

The Windows results are checked in as `oracle.json`, so a routine run opens no windows. To re-record on Windows x86, run with `STANDARDWASM_RECORD_ORACLE=1`. The recording uses only hidden windows at (-32000, -32000): popups `A`, `B`, `G` and `H`, children `C` and `E` and a disabled child `D` of `A`, and a hidden `WS_OVERLAPPEDWINDOW` `F`. It never asks for the foreground. Every procedure logs every message it receives. Edge replays the 68 operations message for message.

What the recording fixed:
- **SetActiveWindow.** The old window gets `WM_NCACTIVATE(FALSE)`, then `WM_ACTIVATE(WA_INACTIVE, new)`. The new window then gets these, in order:
  - `WM_WINDOWPOSCHANGING` with `SWP_NOSIZE | SWP_NOMOVE`
  - `WM_WINDOWPOSCHANGED` with `0x180B`, only when the window rises in the z-order
  - `WM_ACTIVATEAPP(TRUE)` to every top-level window in z-order, when nothing was active
  - `WM_GETICON` ×3, on the first activation of a captioned window with a system menu
  - `WM_NCACTIVATE(TRUE)`, then `WM_ACTIVATE(WA_ACTIVE, old)`
- **Focus on activation.** `DefWindowProc(WM_ACTIVATE)` focuses the window itself, even over a focused child. If the procedure handles `WM_ACTIVATE` without `DefWindowProc` (window `H`, as WinForms' `Form` does), Windows still moves the focus into the activated window.
- **Focus changes.** The old focus gets `WM_KILLFOCUS` and `WM_IME_SETCONTEXT(FALSE)`. The new focus gets `WM_IME_SETCONTEXT(TRUE)` and `WM_SETFOCUS`. `DefWindowProc(WM_IME_SETCONTEXT)` sends `IMN_CLOSESTATUSWINDOW`/`IMN_OPENSTATUSWINDOW` when the context moves to another top-level window, and `IMN_CLOSESTATUSWINDOW` when focus goes to NULL. Explicit `SetFocus` on an inactive window's child activates first and then refocuses. A disabled ancestor fails with 87.
- **EnableWindow.** `WM_CANCELMODE` comes first. Disabling the focus window clears focus, but disabling an ancestor of the focus does not. `WM_ENABLE` follows.
- **Destroying the active window.** After `WM_UAHDESTROYWINDOW`, the thread deactivates: `WM_NCACTIVATE(FALSE)`, `WM_ACTIVATE(WA_INACTIVE, NULL)`, `WM_ACTIVATEAPP(FALSE)` to every top-level window, then focus to NULL. `WM_DESTROY` follows.
- **Defaults.** `DefWindowProc` returns TRUE for `WM_NCACTIVATE`, and 0 for `WM_ACTIVATE`, `WM_ACTIVATEAPP`, `WM_SETFOCUS`, `WM_KILLFOCUS`, `WM_ENABLE`, `WM_CANCELMODE`, `WM_IME_SETCONTEXT` and `WM_IME_NOTIFY`.

Two recorded values are not reproduced, and the replay says so:
- `WM_WINDOWPOSCHANGING`'s insert-after HWND names another application's window. The host passes `HWND_TOP`.
- `WM_GETOBJECT` comes from accessibility clients on the recording machine, so the recording leaves it out.

`WM_NCACTIVATE`'s lParam is an internal handle, which is recorded only as zero or non-zero.

The script never leaves the thread without an active window and then activates again. After that, a background thread's activation differs (`WM_NCACTIVATE(FALSE)` for the activated window, no `WM_WINDOWPOSCHANGED`), and a focused page is never a background thread.

## Documented, not recorded

The recording thread is never the foreground thread, because making it one would take the foreground from the owner's desktop. A second launch in Edge puts shown popups `P` and `Q` side by side, with a child `K` in `P`. It checks 6 sequences, 65 messages in all, against Microsoft's documentation and the recorded message order:
- `SetActiveWindow(P)` with nothing active.
- A real mouse click on `Q`: `WM_MOUSEACTIVATE`, then activation with `WA_CLICKACTIVE`, focus, `WM_SETCURSOR` and the button messages (Stage 440).
- `SetForegroundWindow(P)` and `GetForegroundWindow`.
- `SetFocus(K)` within `P`.
- The page losing focus: the thread deactivates as when another application is activated.
- The page regaining focus: the last active window is activated again, starting with `WM_ACTIVATEAPP(TRUE)`.

Headless Edge has no OS window focus, so the runner dispatches the page's `blur` and `focus` events to `window`, where `attachActivation` listens. A page focus change, like mouse input, waits in the input queue until the guest next retrieves a message, because it calls window procedures.

## Not covered yet

Each of these is an explicit host diagnostic until covered:
- Destroying the active window while another visible window could take activation. Windows picks the next window by owner and z-order (Stage 442 brings shown windows).
- A `WM_WINDOWPOSCHANGING` handler that changes the activation's z-order move.
- `WM_ACTIVATE` for a minimized window.
- `SetForegroundWindow` while the page does not have focus.
