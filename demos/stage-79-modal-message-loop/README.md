# Stage 79 · Modal message-loop experiment

    npm ci
    npm run demo -- stage-79-modal-message-loop

This is an experiment backing [decision 0026](../../docs/decisions/0026-modal-message-loops.md). It needs Node and Edge. Re-recording the Windows order with `--capture-windows` needs Windows and the .NET 10 SDK with the Windows Desktop runtime.

`Oracle/` is an ordinary .NET 10 WinForms program. It records the order in which posted work, a click handler, a modal `ShowDialog`, the dialog's `Shown` event and a timer run. Its order is checked in as [windows-oracle.json](windows-oracle.json). PR #179 recorded it at `4e65f21b` from three identical runs on Windows 11 with .NET SDK 10.0.302. Following the owner direction on #329, the runner opens no desktop UI by default and compares against that recording. The recording carries a hash of `Oracle/`, so a changed Oracle fails as stale. `npm run demo -- stage-79-modal-message-loop --capture-windows` runs the real Oracle three times, requires the same order each time, and rewrites the recording. That opens real (transparent) WinForms forms.

`app.wat` is the same dispatch logic as Wasm. It imports a message queue (`host-core.mjs`). Two candidates supply a blocking `getMessage`:
- **J:** JS Promise Integration on the page thread, in Node (with `--experimental-wasm-jspi`) and in Edge.
- **W:** a dedicated worker blocking in `Atomics.wait` (`worker-w.mjs`), in a cross-origin-isolated Edge page served from `localhost`.

Expected:
- All three runs print "trace matches Windows".
- Each reports host tasks (and, in Edge, animation frames) during the 100 ms modal, and a per-message round trip in microseconds.
- Each confirms that a Wasm GC object held on the suspended click-handler frame kept its identity and state after the modal loop. Under JSPI that holds even across a garbage collection forced while the frame was suspended.

Results are written to `artifacts/modal-message-loop/results.json`. The runner exits on its own and is not part of `npm test`.
