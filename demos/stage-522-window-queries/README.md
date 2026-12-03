# Stage 522 · GetDlgItem, UpdateWindow, WindowFromPoint and SetClassLongW

Run `npm run demo -- stage-522-window-queries` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after building the compiler (or set `STANDARDWASM_COMPILER_PATH`).

Part of #329 lane C3. Stage 401's trace of the reference app shows WinForms reaching four user32 entries that the browser host lacked:
- `GetDlgItem`, `UpdateWindow` and `WindowFromPoint`, when the form is clicked
- `SetClassLongW`, when it closes. WinForms then sets the class window procedure back to user32's `DefWindowProcW`, found with `GetProcAddress`. wasm32 behaves as x86, so `SetClassLongPtrW` isn't reached.

## Recorded on Windows

The fixture (`Fixture/WindowQueries.cs`) is Stage 520's harness plus an export per entry. The P/Invokes use the shapes WinForms declares. The forms are shown on a private `CreateDesktop` desktop, as in Stage 520, so `UpdateWindow` and `WindowFromPoint` see real windows. `oracle.json` holds the recording, and Edge replays all 138 operations, every message included. The runner makes the launch a desktop launch (`platform.win32Desktop`), as a WinForms launch is, so `user32.dll` exports `DefWindowProcW`. To re-record on Windows x86, run with `STANDARDWASM_RECORD_ORACLE=1`.

## What the recording fixed

- **GetDlgItem** looks only among the window's direct children, hidden ones included.
  - A grandchild isn't found.
  - No match is `ERROR_CONTROL_ID_NOT_FOUND` (1421), and an invalid window is 1400.
- **UpdateWindow** sends `WM_PAINT` at once, without the queue, to the window and to every visible descendant that needs painting. It goes window first, then children top of the z-order first.
  - **Clean window:** nothing happens.
  - **Child invalidated:** the parent's `UpdateWindow` paints that child and its own children.
  - **Called on the child:** only that subtree is painted, and the parent's paint stays queued.
  - **Hidden window:** returns 1 and paints nothing.
  - **Invalid window:** 1400.
- **WindowFromPoint** hit-tests the deepest visible, enabled window under the point with `WM_NCHITTEST`. That's the hit test mouse input already uses (`mouse-input.mjs`).
  - Disabled and hidden children leave the point to their parent.
  - The STATIC's `HTTRANSPARENT` passes it to the parent.
  - A point outside every window gives NULL.
- **SetClassLongW(`GCL_WNDPROC`)** returns the previous procedure and changes the class for windows created afterwards. Existing windows keep their procedure. A window created after `DefWindowProcW` was set receives nothing in the guest procedure.
  - `GCL_STYLE`, `GCL_CBWNDEXTRA` and `GCL_HBRBACKGROUND` are stored and return the previous value.
  - An unknown index fails with `ERROR_INVALID_INDEX` (1413).
  - Other class indexes stay named errors until recorded.
