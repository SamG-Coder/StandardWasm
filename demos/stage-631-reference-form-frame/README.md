# Stage 631 · ReferenceForm's first frame

Stage 631 asks how close the browser host is to showing the unchanged [Stage 72](../stage-72-winforms-windows-reference/README.md) reference app. It compares the app's first frame on Windows with the same frame on the Stage 74 host in Edge, pixel for pixel (#329).

```
npm run demo -- stage-631-reference-form-frame
```

## The real frame

[capture.mjs](capture.mjs) records the frame and runs only on Windows. It:
- publishes the app for win-x86 and starts it through [Stage 401's Capture launcher](../stage-401-winforms-startup-imports/Capture/Program.cs), which runs it suspended in a kill-on-close job on a private `CreateDesktop` desktop. The launcher never switches to that desktop, so nothing appears on screen, in the taskbar or in Alt+Tab;
- loads [FrameHook](FrameHook/FrameHook.cs) through `DOTNET_STARTUP_HOOKS`, so the app's files stay as published. At WinForms' first `Application.Idle`, after the form's creation and first paint, the hook records:
  - the window tree: class, text, styles and rectangles;
  - the form's client pixels, through `GetDC` and `BitBlt`, alpha included.

  It then exits the app.

Three runs must agree before [recorded/reference-frame.win-x86.json](recorded/reference-frame.win-x86.json) is written.

Only the client area is read. Nothing draws the non-client frame on a desktop that is never shown, so a whole-window read returns whatever the screen surface holds there, which isn't the app's.

## The fixture

The browser host can't compile the app itself yet: [Stage 117](../stage-117-winforms-census/results.md) counts what still stops the compiler. Stage 401 records which native entries the app binds, but not the arguments, so the app's own calls can't be replayed.

Instead, [the fixture](Fixture/ReferenceFrame.cs) rebuilds ReferenceForm's window tree on raw Win32 with the recorded geometry and styles, and paints it the way WinForms does:
- **The form and the TableLayoutPanel** fill their background with `SystemColors.Control` through GDI `FillRect`.
- **The labels** are owner-drawn and paint through a 32-bpp buffer, as `OptimizedDoubleBuffer` does: a background fill, then `TextRenderer`'s `DrawTextExW` with its 3-pixel glyph-overhang margins.
- **The TextBox** is comctl32 v6's EDIT with `WS_EX_CLIENTEDGE`, WinForms' Segoe UI 9 pt font and zero margins (`EM_SETMARGINS`, as `TextBoxBase` sets them).
- **The Apply button** is owner-drawn through a buffer:
  - `DrawThemeParentBackground`;
  - the themed push button in its defaulted state (`AcceptButton`);
  - the text, in the rectangle WinForms' button layout computes.
- **Focus:** activating the form focuses the TextBox, as WinForms' Form does, so its caret is in the frame.

The oracle ([Oracle/Program.cs](Oracle/Program.cs)) runs the fixture's exports on the Windows x86 CLR, on a private desktop, and records [oracle.json](oracle.json). `STANDARDWASM_RECORD_ORACLE=1` re-records it.

The oracle refuses to record unless the fixture's frame equals the real app's recorded frame, every pixel and alpha byte, so the fixture stands for ReferenceForm. [verify.mjs](verify.mjs) checks that equality again.

Edge then runs the same fixture DLL through the Stage 74 host and must reproduce, in its 85 operations:
- the first frame;
- the message order of the show: the form's activation, the TextBox's focus and update regions, and the erases and paints;
- the focused TextBox repainted with text;
- 23 `DrawTextExW` cases with `DT_EDITCONTROL` on a memory DC.

Together they show the browser host draws ReferenceForm's first frame as Windows does.

## What the host lacked

Running the fixture in Edge found six differences from Windows. Each was measured on Windows 11 x86 and fixed ([decision 0210](../../docs/decisions/0210-reference-form-first-frame.md)):
1. **`DT_EDITCONTROL`** was a named error. WinForms' `TextRenderer` sets it for every label and button.
2. **A `BitBlt` from a window DC** read only the visible region. Windows reads the screen, so the pixels under `WS_CLIPCHILDREN` children are the children's.
3. **A focused EDIT's `WM_PAINT`** keeps its line at alpha 0, as the focus redraw does.
4. **The caret** keeps each pixel's alpha. It is now a `PATINVERT` with a white brush, not a `DSTINVERT`.
5. **An activating show** invalidates the window before `WM_ACTIVATE`.
6. **A shown form** wholly covered by its `WS_CLIPCHILDREN` child still gets `WM_ERASEBKGND` and `WM_PAINT`.

## Limitations

- **Not the app itself.** The frame comes from a Win32 rebuild of the form, not the app's own code. The two text rectangles WinForms' layout computes (the label margins and the button's text rectangle) were matched to the recording, not derived.
- **Client area only.** The title bar and borders aren't compared.
- **One frame.** This is the first frame at 96 DPI with the Windows 11 Aero theme. Typing, clicking and closing are Stage 401's interaction steps, and their pixels aren't compared.
