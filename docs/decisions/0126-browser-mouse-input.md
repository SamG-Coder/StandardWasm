# 0126 · Browser mouse input as Windows mouse messages

Status: proposed by lane C3 of #329, Stage 440. It builds on decisions 0026 (single guest entry,
JSPI waits), 0083 and 0107 (typed native imports and one-word values) and lane C's message queue
(Stages 370 and 374).

## Problem

WinForms reaches `SetCapture`, `GetCapture`, `ReleaseCapture`, `TrackMouseEvent`, `LoadCursorW`,
`SetCursor`, `GetCursor`, `GetCursorPos`, `SetCursorPos`, `GetMessagePos`, `MapWindowPoints`,
`ClientToScreen`, `GetDoubleClickTime`, `GetSystemMetrics` and `SystemParametersInfoW` (Stage 117
census). Its controls also depend on DefWindowProc's mouse defaults and on how Windows turns hardware
input into `WM_NCHITTEST`, `WM_MOUSEACTIVATE`, `WM_SETCURSOR` and the mouse messages. A browser only
delivers pointer events to a page element.

Hit testing, mouse activation and `WM_SETCURSOR` call guest window procedures. A browser event
handler must not call into the module (decision 0026): the guest may be suspended in `GetMessageW`.

## Decision

1. **Raw input waits in the input queue and is resolved on retrieval.** A pointer event is queued
   as raw mouse input with its screen point, time and key state (`window-messages.mjs`
   `postMouseInput`). The first retrieval that reaches it, always inside `PeekMessageW` or
   `GetMessageW`, resolves it:
   - It hit tests and sends `WM_NCHITTEST`.
   - It decides the message, coordinates, `wParam` and any double click.
   - It updates leave and hover tracking, which may post `WM_MOUSELEAVE` ahead of the input.

   Removing the message sends `WM_MOUSEACTIVATE` for a press in an inactive top-level window (the
   `*ANDEAT` answers discard it), then `WM_SETCURSOR`. Windows does the same work in the retrieving
   thread. A procedure that waits in a nested `GetMessageW` during these sends traps at the JSPI
   boundary, which is the engine's explicit error, not a silent hang.
2. **Moves coalesce.** A move replaces an unresolved move at the tail of the input queue. Queue
   status bits are `QS_MOUSEMOVE` for moves and `QS_MOUSEBUTTON` for presses and wheel.
3. **Screen coordinates are CSS pixels from an element's corner.** `attachMouseInput(element, windows,
   { origin })` treats the element as the virtual screen at `origin`, with one CSS pixel per guest
   pixel. That matches decision 0083's display (96 DPI per CSS pixel). Lane D's presenter places the
   window surfaces on that element. `MSG.pt` and `GetMessagePos` report the queued point.
4. **The Stage 440 oracle fixes what can be recorded with hidden windows.** That covers capture,
   `TrackMouseEvent`, cursors, coordinate mapping, metrics and DefWindowProc's mouse messages. The
   hardware-input rules (target selection, `HTTRANSPARENT`, activation order, double clicks, wheel
   routing, hover and leave) need real input on a shown window. They're implemented from Microsoft's
   documentation and checked in Edge against real Playwright input, marked "documented, not recorded".
5. **Cursors are CSS keywords.** System cursors map to the CSS keyword for the same shape. Cursors CSS
   has no keyword for (`IDC_UPARROW`, `IDC_PIN`, `IDC_PERSON`) are reported to the presenter's
   `onUnsupported` callback instead of being drawn as another shape. The guest's cursor state stays
   exact either way. `SetCursor(NULL)` is `cursor: none`.
6. **One metrics profile.** `system-metrics.mjs` reports the recorded Windows 11 default mouse
   settings. A page can't read the user's Windows settings. An unknown metric index or SPI action is
   a diagnostic, never zero. Stage 443 adds the frame metrics to the same table.
7. **Wheel deltas.** One wheel notch is `WHEEL_DELTA` (120). Chromium reports a notch as 100 CSS
   pixels, and a line mode delta as one of `SPI_GETWHEELSCROLLLINES`, so pixels scale by 1.2 with the
   remainder carried. Down and forward are opposite signs. The wheel goes to the window under the
   pointer, because the recorded routing is `MOUSEWHEEL_ROUTING_MOUSE_POS`.

## Deviations and diagnostics

- The host has no z-order yet (Stage 442). Overlapping top-level windows, or overlapping visible
  sibling children under the pointer, are a host diagnostic, not a guess at which is on top.
- With capture, leave tracking compares the pointer with the tracked window's rectangles and sends no
  `WM_NCHITTEST`. That's what capture implies for the other messages, and Windows documents nothing
  more specific.
- A window's class style and class cursor are taken at creation. `SetClassLong` for them fails with
  `ERROR_INVALID_INDEX` in this host, so they can't diverge later.
- Diagnostics until covered:
  - non-client hit testing and the `WM_NC*` defaults (Stage 443)
  - `HTERROR`, and input over a disabled top-level window
  - `WM_XBUTTON*` defaults
  - resource cursors, and `SetCursorPos`
  - a second simultaneous tracked window
  - mirrored (RTL) mapping
