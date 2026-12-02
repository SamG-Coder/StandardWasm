# 0127 · The window activation sequence and the launch's foreground

Status: proposed by lane C3 of #329, Stage 441. It builds on decision 0126 (input resolved during
retrieval), lane C's window state (Stages 309, 310 and 370) and lane E's IMM32 host (decision 0122).

## Problem

Before this stage, activation in the host set the active window and moved the focus, sending only
`WM_KILLFOCUS` and `WM_SETFOCUS`. WinForms' `Form` builds its `Activated`/`Deactivate` events,
`ActiveControl` restoration and caption state on the rest of Windows' sequence:
- `WM_NCACTIVATE`, `WM_ACTIVATE`, `WM_ACTIVATEAPP`
- the z-order `WM_WINDOWPOSCHANGING`/`WM_WINDOWPOSCHANGED`
- the IME context messages that accompany every focus change

## Decision

1. **One activation path.** `window-state.mjs`'s `activate` and `changeFocus` produce the recorded
   sequence for every caller:
   - `SetActiveWindow`, `SetFocus` and `SetForegroundWindow`
   - mouse activation (decision 0126, with `WA_CLICKACTIVE`)
   - DefWindowProc's `WM_ACTIVATE`, and the page focus

   DestroyWindow calls `releaseActivation` after `WM_UAHDESTROYWINDOW`, so destroying the active
   window deactivates the thread before `WM_DESTROY`, as recorded.
2. **A z-order of top-level windows.** A new window starts on top, and activation raises it with
   `WM_WINDOWPOSCHANGING`/`WM_WINDOWPOSCHANGED`. Activation writes its `WINDOWPOS` into guest memory 0,
   which `resource-host.mjs` lends through `windows.useMemory`. The insert-after HWND is `HWND_TOP`:
   Windows names another application's top window there, and a launch has none.
3. **Focus follows activation as recorded.** `DefWindowProc(WM_ACTIVATE)` focuses the window. When the
   procedure handles `WM_ACTIVATE` itself and focus is still outside the window afterwards, the host
   focuses it, as Windows does. WinForms' `Form` relies on this.
4. **The default IME window's status notifications.** `DefWindowProc(WM_IME_SETCONTEXT)` keeps one
   status-window owner per thread. It sends `IMN_CLOSESTATUSWINDOW`/`IMN_OPENSTATUSWINDOW` when the
   context moves to another top-level window, and `IMN_CLOSESTATUSWINDOW` when focus goes to NULL.
   That is the en-US, no-composition thread that lane E's IMM32 host also reproduces.
5. **The page's focus is the foreground.** Windows' foreground rules can't be recorded without taking
   the owner's foreground, so they follow Microsoft's documentation:
   - While the page has focus, the launch is the foreground application. `GetForegroundWindow` returns
     its active window, and `SetForegroundWindow` activates.
   - Losing focus deactivates the thread as when another application is activated.
   - Regaining focus reactivates the last active window, starting with `WM_ACTIVATEAPP(TRUE)`.

   The change calls window procedures, so `attachActivation` queues it as input that runs at the next
   retrieval (decision 0026).
6. **Background activation is out of scope.** A Windows thread that lost activation and activates
   again as a background thread gets a different sequence. A focused page never is one, so that
   sequence is neither recorded nor reproduced.

## Deviations and diagnostics

- `WM_NCACTIVATE`'s lParam is a fixed non-zero token where Windows passes an internal handle.
  DefWindowProc only tests it for -1.
- `WM_GETOBJECT` isn't sent. On Windows it comes from accessibility clients.
- Diagnostics until covered:
  - choosing the next window when the active window is destroyed while another visible window exists
  - a `WM_WINDOWPOSCHANGING` that changes the activation's move
  - minimized activation
  - `SetForegroundWindow` without page focus
