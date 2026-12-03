# 0210 · ReferenceForm's first frame, interaction and close

Status: accepted for #329 (Claude, lane C3b). The number was assigned by the coordinator. Stages 631, 632 and 633 are the evidence.

## Problem

The unchanged Stage 72 reference app can't run on the browser host yet, so it wasn't known how close the host was to drawing its form. Stage 401 records only which native entries the app binds, without arguments, so its calls can't be replayed.

## Decision

- **The real frame.** It is recorded on Windows x86 without showing anything on screen.
  - Stage 401's Capture launcher starts the app on a private desktop, never switched to, in a kill-on-close job with a timeout.
  - A startup hook records the window tree and the form's client pixels at the first `Application.Idle`.
  - Only the client area is read: nothing draws the frame of a window on a desktop that is never shown, so the screen surface there isn't the app's.
- **The fixture.** It rebuilds ReferenceForm's window tree on raw Win32, with WinForms' painting.
  - The oracle refuses to record unless the fixture's Windows frame equals the real app's, so the fixture stands for the form.
  - Edge replays the fixture through the Stage 74 host and must match it pixel for pixel, along with the message order.
- **Host corrections.** Running the fixture in Edge found six differences from Windows, each measured on Windows 11 x86:
  1. **`DT_EDITCONTROL`** (`TextFormatFlags.TextBoxControl`, which `TextRenderer` sets for labels and buttons) was a named error. Measured behaviour:
     - A line after the first whose bottom passes the rectangle isn't drawn. The return value and `uiLengthDrawn` stop before it.
     - A word that doesn't fit on a line of its own breaks after its last character that fits.
     - `DT_CALCRECT` and single lines are unchanged.
     - Expanded tabs, ellipses, and `&` in a broken word remain named errors.
  2. **Blits from a window DC** read the window's whole client rectangle on its top-level surface. Previously they read only the visible region. Windows reads the screen regardless of the source DC's clipping, so pixels under `WS_CLIPCHILDREN` children are the children's. The form's `GetDC`/`BitBlt` capture returned nothing because its TableLayoutPanel covers the form.
  3. **A focused EDIT's `WM_PAINT`** ends with the focus redraw's line pass. Its line is the plain fill with alpha 0, not the opaque theme fill.
  4. **The caret** inverts colour and keeps alpha (0x00FFFFFF becomes 0x00000000). It is now a `PATINVERT` with a white brush. A `DSTINVERT` on a window DC also flips the alpha byte. This amends decision 0147.
  5. **An activating show** invalidates the window and its children before `WM_ACTIVATE`, and erases after it. So the TextBox already has its update region when WinForms focuses it.
  6. **A shown window keeps its `WS_CLIPCHILDREN` children's area in its own update region.** A form wholly covered by its child still gets `WM_ERASEBKGND` and `WM_PAINT`. The erase test asks what ancestors and siblings leave visible, not the window's own clipped children. `InvalidateRect` still leaves clipped children out (Stage 520).

- **Interaction (Stage 632).** The fixture also replays Stage 401's posted inputs: typing "Ada" and clicking Apply. Each frame must equal the real app's frame, recorded the same way. Five more differences were found and fixed:
  1. **Typing into a focused edit** redraws its line as the focus redraw does: alpha 0 over the plain fill. An unfocused edit still draws straight on the window (Stage 521).
  2. **The caret is hidden while a focused edit draws**, so moving it afterwards doesn't leave a stale inversion.
  3. **A shown edit losing the focus** invalidates its client, so its line repaints with the opaque theme fill (a `WM_PAINT` follows on Windows). Its border isn't redrawn.
  4. **`SetWindowPos` sizes a visible child in place**, as WinForms' AutoSize labels do. The whole child is invalidated, as for a top-level window (decision 0134), and the parent repaints what a shrinking child uncovers. Moving or restacking a visible child remains a named error.
  5. **`DefWindowProcW(WM_NCCALCSIZE)`** accepts a visible child.

- **Close (Stage 633).** After those steps, `WM_CLOSE` is posted. The fixture's window-lifetime messages, its exit code and the windows left must equal the real app's, recorded on a private desktop with thread message hooks.
  - **Destroying the shown active window:** the window is hidden first. Its activation and focus are then cleared without `WM_NCACTIVATE`, `WM_ACTIVATE`, `WM_ACTIVATEAPP` or `WM_KILLFOCUS`; the focus window gets only `WM_IME_SETCONTEXT(FALSE)` and, through `DefWindowProc`, `IMN_CLOSESTATUSWINDOW`.
  - Stage 441's deactivation before `WM_DESTROY` still applies to windows that aren't shown.
  - Another visible window that could take the activation remains a named error.
- **x64.** The x64 app's frames, pixels and window tree, equal the win-x86 ones. Stage 632's capture checks this each time it records.

## Result

ReferenceForm's first frame has 51,840 pixels, alpha included. The browser host draws it exactly as Windows does:
- the form and TableLayoutPanel backgrounds
- both labels
- the focused TextBox with its themed border, alpha-0 line and caret
- the default Apply button

The frames after typing "Ada" and after clicking Apply match too (Stage 632). So does the close: its messages, the exit code and the destroyed windows (Stage 633).

## Not covered

- The app's own code. The fixture stands in for it; the label margins and the button's text rectangle were matched to the recording, not derived from WinForms' layout.
- The non-client frame and other DPIs and themes.
- Hover and mouse-move: inputs are posted, as Stage 401 posts them.
