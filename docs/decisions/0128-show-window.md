# 0128 · ShowWindow and visibility

Status: proposed by lane C3 of #329, Stage 442. It builds on decisions 0127 (activation) and 0126.

## Problem

Before this stage, the host had no `ShowWindow`. A WinForms form and every control become visible
through `ShowWindow` (forms) and `SetWindowPos(SWP_SHOWWINDOW | NOSIZE | NOMOVE | NOZORDER | NOACTIVATE)`
(child controls, `Control.SetVisibleCore`). Windows sends `WM_SHOWWINDOW` and a `WINDOWPOS` pair
whose flags WinForms reads.

## Decision

1. `window-show.mjs` reproduces the Stage 442 recording for the non-activating commands, and the
   `SetWindowPos` show/hide form:
   - the result (24 or 0)
   - the message order
   - the exact flags, including what Windows adds in `WM_WINDOWPOSCHANGED`
   - the hidden-parent short form
   - the first-show `WM_SIZE`/`WM_MOVE` of overlapped windows
   - the repeat behavior

   `user32!SetWindowPos` sends show and hide requests here and everything else to
   `window-geometry.mjs`.
2. Activating commands on hidden top-level windows nest decision 0127's activation between
   `WM_WINDOWPOSCHANGING` and `WM_WINDOWPOSCHANGED`, as the recording orders them. They are
   documented, not recorded, because a background recorder activates as a background thread.
3. A window that becomes visible on the virtual screen is invalidated with an erase request through
   `window-paint.mjs`, so `WM_PAINT` follows. Windows erases during the `SetWindowPos`. The host
   defers the erase to painting, as `SWP_DEFERERASE` does. Since Stage 443, `WM_NCPAINT` comes before
   `WM_WINDOWPOSCHANGED`. A window off the screen, like the recording's, is not invalidated on either.

## Diagnostics until covered

- minimize and maximize
- hiding a window that holds the focus or the activation (Windows activates another window)
- the visible-window command combinations the recording doesn't cover
- `WINDOWPOS` rewrites
- combined show and move
