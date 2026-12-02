# 0134 · Move/size loops and caption buttons as a tracking mode

Status: proposed by lane C3 of #329, Stage 445. Approved in principle by the coordinator on #329, with
three conditions: exact recorded answers, an explicit deviation with a warning and a strict mode, and
#420 for true modal semantics. It builds on decisions 0026 (JSPI waits), 0126 (mouse input), 0131
(activation) and 0133 (the frame).

## Problem

On Windows, dragging the caption or a frame edge, or pressing a caption box, runs a **modal loop
inside DefWindowProcW**: `WM_SYSCOMMAND(SC_MOVE/SC_SIZE)` or the box's tracking doesn't return until
the button is released. The host can't block there. A managed WNDPROC is entered through a JS frame
(#360's retained-token dispatch), and a JSPI suspension can't cross JS frames.

## Decision

1. **Tracking mode.** `DefWindowProcW` starts the loop and returns at once. From then on, input
   retrieval (decision 0126) feeds raw pointer input to the loop instead of the window, and produces
   the loop's messages in Microsoft's documented order:
   - **start:** `WM_ENTERSIZEMOVE`, then for sizing `WM_GETMINMAXINFO` (track limits), then capture
   - **move:** `WM_MOVING`/`WM_SIZING` (the procedure may change the RECT), clamping to the track
     size, then SetWindowPos
   - **release:** `WM_CAPTURECHANGED`, then `WM_EXITSIZEMOVE`
   - **caption boxes:** a release over the pressed box releases capture and sends the box's
     `WM_SYSCOMMAND`

   A caption or frame press activates its window inside `WM_NCLBUTTONDOWN`, because
   `WM_MOUSEACTIVATE` answered `MA_NOACTIVATE`.
2. **Recorded pieces.** `DefWindowProcW`'s own answers to every loop message, and the non-client
   button-up and move defaults, come from a hidden-window recording (Stage 445). The SetWindowPos steps
   are Stage 371's recorded geometry, now for shown top-level windows too.
3. **Documented, not recorded.** The loop's order and the press → `WM_SYSCOMMAND` mapping can't be
   recorded. The live loop reads only hardware input and would move, clip or capture the owner's
   cursor, which the owner's direction rules out. Edge checks them with real pointer input.
4. **Deviation reporting.** Code after the `DefWindowProcW` call in a WNDPROC runs before the
   interaction ends, which on Windows happens only afterwards.
   - The first such loop in a launch logs a console warning.
   - `configureModalLoops(windows, { strict: true })` makes the loop throw instead.
   - #420 removes the deviation by entering WNDPROCs from Wasm without a JS frame, so JSPI can span
     the loop.
5. **Repainting.** A shown top-level window that changes size gets `WM_NCPAINT` before
   `WM_WINDOWPOSCHANGED` and a whole-client invalidation. That's a superset of the area Windows exposes
   (CS_HREDRAW/CS_VREDRAW aside), and it only means extra `WM_PAINT` work.

## Diagnostics until covered

- the keyboard loop
- the system menu
- minimize and maximize
- moving or sizing visible children
- the boxes' pressed and hover look
