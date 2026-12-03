# Stage 499 · Check boxes, radio buttons and group boxes

Run `npm run demo -- stage-499-check-and-radio-buttons` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test`.

Lane D2 of #329, [decision 0170](../../docs/decisions/0170-button-and-static-system-classes.md). The
stage shares Stage 497's fixture (`Fixture/Controls.cs`) and runner (`controls-stage.mjs`). The fixture
creates hidden comctl32 v6 BUTTON controls under a hidden parent inside the Common Controls 6 context,
as `EnableVisualStyles` does. No window is ever shown.

The Windows x86 CLR ran the operations (`operations.json`) once against real user32 and comctl32 v6 and
recorded each result, the parent's message log and the printed pixels in `oracle.json`.
`STANDARDWASM_RECORD_ORACLE=1` re-records it. Edge compiles the same DLL and replays the operations
through the Stage 74 host, where all 233 must match.

- **Types:** `BS_CHECKBOX`, `BS_AUTOCHECKBOX`, `BS_3STATE`, `BS_AUTO3STATE`, `BS_RADIOBUTTON`,
  `BS_AUTORADIOBUTTON` in two `WS_GROUP` groups, and `BS_GROUPBOX`.
- **Behavior:**
  - creation messages, dialog codes, `BM_GETSTATE` with the check bits
  - `BM_SETCHECK`/`BM_GETCHECK` on two- and three-state types, and `WS_TABSTOP` following an
    automatic radio button's check
  - mouse clicks, Space and `BM_CLICK`: toggling, three-state cycling, and an automatic radio button
    unchecking its group
  - the `BN_CLICKED` a radio button sends when it gains focus unchecked
- **Painting, pixel for pixel:** check boxes unchecked, checked, pushed, disabled and hot; an
  indeterminate three-state box; radio buttons unchecked and checked; group boxes enabled and
  disabled. The parent's log covers `DrawThemeParentBackground`, `WM_CTLCOLORSTATIC` and
  `NM_CUSTOMDRAW`.
