# 0147 · Message waits and the caret in the browser

Status: proposed by lane C3 of #329 with Stages 446 and 447. Builds on decisions 0026 (JSPI waits),
0116 (window DCs), 0126 (browser input) and 0128 (the presenter).

## Problem

WinForms' `Application.Run` idles in `WaitMessage` after `PeekMessage(PM_NOREMOVE)` finds nothing.
`Control.WaitForWaitHandle` waits in `MsgWaitForMultipleObjectsEx`. Both wake on *new* input, which is
queue state that no earlier stage modeled. Text controls show a blinking caret that Windows draws
outside any `WM_PAINT`.

## Decision

1. **Change bits in the thread queue.** The queue (window-messages.mjs) keeps the QS_* bits of input
   that arrived since a call last checked it. The Stage 446 Windows recording fixed who clears them:
   - `PeekMessage` and `GetMessage` clear every bit, whatever their filters, except
     `QS_ALLPOSTMESSAGE`, which only an unfiltered call clears.
   - `GetQueueStatus` clears the bits it is asked about.
   - `WaitMessage` and `MsgWaitForMultipleObjectsEx` clear nothing.

   Timers and paint have no arrival event, so they set their bit lazily, whenever the queue is
   examined:
   - A timer sets `QS_TIMER` when it comes due, and again after each re-arm.
   - Paint sets `QS_PAINT` when an update region first appears.
2. **Waits are JSPI suspends** (decision 0026), as `GetMessageW` is. They return at once when they can.
   Otherwise they suspend the guest until an arrival or the next unannounced timer, re-check, and
   honour their timeout. A launch has one thread and no managed code runs while it waits, so no kernel
   object can become signaled during a wait. `MsgWaitForMultipleObjectsEx` with an `INFINITE` timeout
   and no wake-mask input is a located diagnostic, like kernel32's single-thread waits.
3. **`MsgWaitForMultipleObjectsEx` follows the recorded order.**
   - The count is checked first.
   - Without `MWMO_WAITALL`, input wins over handles, and handles are validated only after input.
   - With `MWMO_WAITALL`, the wait needs every handle signaled and the input condition met.

   Event handles are the launch's kernel32 handle table (thread-handle-host.mjs), so CoreLib's events
   and user32's waits see the same objects. `MWMO_ALERTABLE` is accepted because a launch cannot
   queue an APC, so an alertable wait behaves exactly like a plain one.
4. **One caret per launch thread** (window-caret.mjs), with the recorded state rules. The caret draws
   as a `PatBlt` through lane D's GDI host: originally `DSTINVERT`, now `PATINVERT` with a white brush,
   because Stage 631 measured that the caret keeps each pixel's alpha (amended for #329, lane C3b). The DC is acquired over the owner's shared
   surface (decision 0116), with the caret rectangle clipped to the client DC's visible region:
   - A hidden window draws nothing.
   - The same rectangles are inverted again to restore the pixels.
   - Lane D's presenter learns of each change when the DC is released (decision 0128).

   Blinks run on a browser interval at `GetCaretBlinkTime`, which fires only while the guest is
   suspended or idle, so a blink never interleaves with guest drawing. `BeginPaint` hides the owner's
   caret and `EndPaint` shows it again.

## Differences from Windows, all documented in the stage READMEs

- **Unrecorded rules.** Hardware input, paint and browser activation follow Microsoft's documented
  change-bit rules. Recording them would need real desktop input or shown windows. Browser activation
  changes count as `QS_SENDMESSAGE`.
- **Blink timing.** Blink phases follow browser timer delivery, so they can drift by a task's length.
- **Unimplemented carets.** Gray and bitmap carets are a located diagnostic.
- **TIMERPROC.** A non-null TIMERPROC (Stage 372) stays a diagnostic. It would need a retained decision
  0098 token called from `DispatchMessageW`, and WinForms passes null.

## Engine requirements

JavaScript Promise Integration (`WebAssembly.Suspending`/`promising`), as for `GetMessageW`.
