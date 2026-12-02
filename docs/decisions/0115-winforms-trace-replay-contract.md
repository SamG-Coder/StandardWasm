# 0115 · WinForms reference traces and the Edge replay contract

Status: proposed in #331 (Claude, lane F of #329).

The WinForms lanes of #329 need one acceptance oracle: the same compiled fixture, the same input,
and a comparison that names the first difference. Stage 400 provides it. This decision fixes the
trace format, the input semantics and the three page hooks that a browser launcher must offer for
the replay to go past "not reached".

## Trace

- Each fixture is an ordinary WinForms executable. Its shared `TraceLog` writes one JSON object per
  line to standard output with `Console.Out.WriteLine(string)`, which is inside the console host
  contract (decision 0039). The trace is part of the compiled application, so Windows and the browser
  run identical bytes. No test hook reaches into the process.
- Every line has `seq`, `event`, an optional `target` (control name, `form` for the form), the form's
  `client` size in device pixels and the innermost focused control (`focus`). Events add their own
  fields: key codes, characters, mouse buttons and positions, text, DPI and font, control bounds.
- The startup sequence ends at a fixed idle point: `Shown` → `Layout` → `BeginInvoke` → one `Timer`
  tick. Drivers send no input before `Timer`.
- `Layout` lists every control's window rectangle, borders included, and named parts (list items,
  tab headers, cells, tool strip items) in form client coordinates. Drivers take click positions
  from it, so scripts never hard-code pixels.

## Comparison

- `Paint` lines are excluded from the ordered comparison. Their count and clip rectangles depend on
  invalidation timing on both platforms. The `paints` gate requires at least one form `Paint`.
- `seq`, `clip` and the `Main` event's `runtime` and `os` are ignored. All other fields must match
  exactly and in order. The checked-in references under
  `demos/stage-400-winforms-reference-traces/traces/` store only the compared fields.
- Gates, in order: **compiles**, **run** (`Run` line, written just before `Application.Run`),
  **window** (`HandleCreated` on the form), **paints**, **trace**. A gate after a failed one is
  "not reached".

## Input

A script step clicks a named control or part (its integer center, or `at` offsets), types lowercase
letters, digits, spaces and periods, presses a named key, waits for an owned dialog, captures the
client area, or closes the form as its caption button does. Each step names the trace event that
shows it arrived (`until`; for keys also `down`).

- **Windows:** messages are posted to the window under the point or to the thread's focus window
  (key-down, wait for the `down` event, key-up), and the driver synchronizes with the UI thread
  through a sent `WM_NULL`. This needs no foreground activation and does not move the real cursor.
  The form is made topmost without activation, because WinForms checks `WindowFromPoint` before it
  raises `Click`.
- **Edge:** Playwright's Chromium keyboard and mouse, which dispatch CDP `Input.dispatchKeyEvent`
  and `Input.dispatchMouseEvent`, against the surface element described below.
- ListView and TreeView raise `MouseUp` from the real cursor position after native drag detection,
  so their scripts use the keyboard only. Windows decides F10 and Alt menu activation from the real
  keyboard state, so menus are opened by clicking them.
- The x64 and win-x86 apphosts of each fixture must both reproduce the reference.

## Page hooks a launcher must provide

1. **Trace transport.** Each standard-output chunk is dispatched as a bubbling `CustomEvent`
   named `standardwasm-stdout` with the text as `detail`, on `#drop`, as `standardwasm-winevent`
   is today.
2. **Window surface.** A top-level window's client area is an element with a `data-win32-client`
   attribute (its HWND). Its box is the client rectangle in CSS pixels; the driver scales client
   coordinates by the box width divided by the traced client width. An owned modal window is a
   second such element.
3. **Close.** The frame's close button carries `data-win32-close`.

A host maps a pointer position to a device pixel with `floor(cssOffset × devicePixelRatio)`,
using the fractional coordinates of `PointerEvent`. Chromium's `MouseEvent.clientX` is an integer,
and at 150% it cannot address every device pixel. The driver aims at the middle of the target
device pixel. `driver-check/verify-driver.mjs` checks these hooks and the mapping against a mock
launcher at 96 and 144 DPI.

Until a launcher provides these, the driver reports the launcher's terminal state, the compiler's
diagnostic triple, and the first gate that was not reached. It never fails because a hook is missing.

## DPI

Captures run at the display's DPI and are named `<fixture>.windows-<dpi>dpi.jsonl`. The Edge replay
uses a device scale factor of DPI/96. The recorded references are at 96 DPI.

## Recorded references are fixed inputs

Following the owner's direction on #329 (2026-12-02), routine checks do not open real WinForms
windows. The checked-in Windows traces are fixed inputs. The runner replays against them in Edge.
The Windows capture runs only with `--capture-windows`, when the references are deliberately
re-recorded.
