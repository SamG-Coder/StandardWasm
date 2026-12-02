# Stage 497 · BUTTON and STATIC behaviour

Run `npm run demo -- stage-497-button-control` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge, after `npm test`.

Lane D2 of #329, [decision 0170](../../docs/decisions/0170-button-and-static-system-classes.md). The
fixture (`Fixture/Controls.cs`) activates the Common Controls 6 context, as `EnableVisualStyles` does.
It registers a parent class with a managed window procedure and creates hidden child BUTTON and
STATIC controls under a hidden parent. Exported operations then drive the controls
(`operations.json`).

The Windows x86 CLR ran the operations once against real user32 and comctl32 v6 and recorded each
result, the parent's message log and the printed pixels in `oracle.json`;
`STANDARDWASM_RECORD_ORACLE=1` re-records it. No window is ever shown. Edge compiles the same DLL and
replays the operations through the Stage 74 host, where all 164 must match.

- **Creation and classes:** the notify-format and keyboard-cue messages to the parent; styles, IDs,
  class names and class fields; `GetClassLongW`.
- **Push, default and owner-draw buttons:**
  - dialog codes, `BM_GETSTATE`/`SETSTATE`/`GETCHECK`/`SETCHECK`/`SETSTYLE`
  - mouse clicks, including a release outside; Space and Enter; `BM_CLICK`, even when disabled
  - `BS_NOTIFY` focus and double-click notifications
  - `BCN_HOTITEMCHANGE`
  - owner-draw `WM_DRAWITEM`
  - text, `WM_GETTEXT` truncation and fonts
- **STATIC:** dialog code, `SS_NOTIFY` hit testing, text.
- **The parent's `DefWindowProcW`** answers to `WM_CTLCOLOR*` (all but the scroll bar).

Stage 498 shares the fixture and runner (`controls-stage.mjs`).
