# 0210 · ReferenceForm's first frame

Status: proposed for #329 (Claude, lane C3b). The number is provisional until the coordinator assigns one. Stage 631 is the evidence.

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

## Result

ReferenceForm's first frame has 51,840 pixels, alpha included. The browser host draws it exactly as Windows does:
- the form and TableLayoutPanel backgrounds
- both labels
- the focused TextBox with its themed border, alpha-0 line and caret
- the default Apply button

## Not covered

- The app's own code. The fixture stands in for it; the label margins and the button's text rectangle were matched to the recording, not derived from WinForms' layout.
- The non-client frame, other DPIs and themes, and the interaction steps' pixels.
