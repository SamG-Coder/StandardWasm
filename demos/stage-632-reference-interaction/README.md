# Stage 632 · ReferenceForm's interaction

Stage 632 extends [Stage 631](../stage-631-reference-form-frame/README.md) from the first frame to the reference interaction. On the Stage 74 host in Edge, the user types "Ada" into the TextBox and clicks Apply. Each resulting frame is compared pixel for pixel with the unchanged [Stage 72](../stage-72-winforms-windows-reference/README.md) app's frames on Windows (#329).

```
npm run demo -- stage-632-reference-interaction
```

## The real frames

[capture.mjs](capture.mjs) runs on Windows only. It uses Stage 631's [frame-capture.mjs](../stage-631-reference-form-frame/frame-capture.mjs):
- the unchanged app runs on a private desktop that is never shown, in a kill-on-close job with a timeout;
- its startup hook drives [Stage 401's interaction](../stage-401-winforms-startup-imports/README.md) with messages it posts to the app's own windows:
  - `WM_CHAR` 'A' 'd' 'a' to the TextBox, confirmed when its text reads "Ada";
  - `WM_LBUTTONDOWN` and `WM_LBUTTONUP` at the Apply button's centre, confirmed when the preview reads "Hello, Ada".

The hook records the form's client pixels and window tree at the first frame and after each step. Three runs must agree before [recorded/reference-interaction.win-x86.json](recorded/reference-interaction.win-x86.json) is written. The x64 app is recorded as well: its frames, pixels and window tree, must equal the win-x86 ones. They did on 2026-12-04, so one recording serves both architectures, Stage 631's first frame included.

## The fixture

The fixture is Stage 631's Win32 rebuild of ReferenceForm. `Type` and `Click` post the same messages and pump them. Its button does what WinForms' Button does on a click:
- `WM_LBUTTONDOWN` takes the focus and the mouse capture;
- `WM_LBUTTONUP` releases the capture and raises Click.

The Click handler sets the preview label's text. The AutoSize label then takes the width WinForms measured (62 pixels) and repaints.

The oracle refuses to record unless every fixture frame (first, typed, clicked) equals the real app's. [verify.mjs](verify.mjs) checks the same frames again. Edge must then reproduce all 12 operations, frames included.

## What the host lacked

These five differences were found and fixed, each measured on Windows ([decision 0210](../../docs/decisions/0210-reference-form-first-frame.md)):
1. **Typing into a focused edit** redraws its line as the focus redraw does, so the line keeps alpha 0. An unfocused edit still draws straight onto the window (Stage 521).
2. **The caret is hidden while a focused edit draws.** Moving it afterwards then restores the new pixels instead of leaving a stale inversion.
3. **A shown edit that loses the focus** invalidates its client, so its line repaints with the opaque theme fill. Its border isn't redrawn.
4. **`SetWindowPos` can size a visible child in place,** as the AutoSize label does. The whole child is invalidated, as for a top-level window (decision 0134), and a parent repaints what a shrinking child uncovers. Moving or restacking a visible child remains a named error.
5. **`DefWindowProcW(WM_NCCALCSIZE)`** accepts a visible child.

## Limitations

- **Same as Stage 631:** a Win32 stand-in for the app, the client area only, 96 DPI and the Aero theme.
- **Posted input:** no mouse-move or hover. The button's pressed state is painted but not captured; the frame is taken once the click has completed.
- **Not covered:** the third Stage 401 step (closing the form) has no frame to compare.
