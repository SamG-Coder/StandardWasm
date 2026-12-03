# Stage 521 · The EDIT class

Run `npm run demo -- stage-521-edit-control` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after building the compiler (or set `STANDARDWASM_COMPILER_PATH`).

Part of #329 lane C3, [decision 0167](../../docs/decisions/0167-edit-system-class.md). WinForms' TextBox is the system EDIT class. This stage adds a single-line EDIT to the browser host (`edit-class.mjs`), on lane D2's system-class seam beside BUTTON and STATIC. It is the shape WinForms creates under visual styles: `ES_LEFT | ES_AUTOHSCROLL`, `WS_EX_CLIENTEDGE`, Segoe UI 9 pt.

## Recorded on Windows

`oracle.json` holds the recording, so a routine run opens no windows. The fixture (`Fixture/EditControl.cs`, Stage 520's harness plus EDIT) runs `operations.json` inside the Common Controls 6 context, on the Windows x86 CLR:
- **Hidden edits under a hidden form:**
  - send them text, selection, undo, limit, margin, password and focus messages, `WM_CHAR` and `WM_KEYDOWN`
  - read their text and window and class longs
  - print them with `WM_PRINTCLIENT`
- **A shown form with a TextBox,** on a private `CreateDesktop` desktop as in Stage 520, captured through `GetDC` and `BitBlt`.

Two edits are subclassed, so the log records the edit's own messages as well as the form's. Edge replays all 411 operations through the Stage 74 host and compares every result, message and pixel exactly.

To re-record on Windows x86, run with `STANDARDWASM_RECORD_ORACLE=1`. `tools/EditFontMargins` re-records `edit-font-margins.json`, and `tools/GdiThemes` re-records the theme snapshot that now includes the Edit parts.

## What the recording fixed

- **Class.** `CS_GLOBALCLASS | CS_PARENTDC | CS_DBLCLKS`, four extra bytes, the I-beam cursor, no brush. `WM_GETDLGCODE` answers `DLGC_WANTCHARS | DLGC_HASSETSEL | DLGC_WANTARROWS`.
- **Notifications.**
  - Creation with text sends `EN_UPDATE` then `EN_CHANGE`. Creation without text sends neither. Both are followed by `WM_NOTIFYFORMAT` and `WM_QUERYUISTATE`.
  - Every change sends `EN_UPDATE` then `EN_CHANGE`.
  - Typing past the limit (30000; `EM_SETLIMITTEXT` 0 means `0x7FFFFFFE`) sends `EN_MAXTEXT` instead.
- **Editing.**
  - `WM_SETTEXT` resets the selection, the modified flag and the undo buffer.
  - `EM_REPLACESEL` with wParam TRUE can be undone. `EM_UNDO` reselects the restored text, and the next undo redoes.
  - `EM_SETSEL` orders its ends.
  - Backspace, Delete, Left, Home and End.
  - `EM_SETREADONLY` and `EM_SETPASSWORDCHAR` restyle through `WM_STYLECHANGING` and `WM_STYLECHANGED`. `ES_PASSWORD` starts with U+25CF.
- **Layout.**
  - The text starts 1 pixel in from the client edge, plus the left margin. It starts 1 pixel down only when the client is at least the line height plus 2 high.
  - `WM_SETFONT` sets the font's margins. They come from the font's glyph bearings, so they are recorded per font, for the 144 fonts of lane D's snapshot.
  - `EM_POSFROMCHAR` reports y 0. Character positions include the font's kerning pairs: "Te" is a pixel tighter, as comctl32 places it.
- **Focus.** `WM_SETFOCUS` and `WM_KILLFOCUS` were sent directly; activating a window on the private desktop is a background activation, which a focused page never is.
  - `WM_SETFOCUS` redraws, shows the caret at the caret's character and sends `EN_SETFOCUS`.
  - `WM_KILLFOCUS` sends `EN_KILLFOCUS`.
- **Painting.**
  - **Background.** With the default `WM_CTLCOLOREDIT` brush (`COLOR_WINDOW`'s), the client area is an opaque (alpha 0xFF) fill in the theme's `EP_EDITTEXT` colour. Any other brush is `FillRect`, including a parent's own brush and the read-only or disabled `WM_CTLCOLORSTATIC` answer.
  - **Selection.** The highlight shows when focused or `ES_NOHIDESEL`. It runs from the selection's first boundary to one pixel past its last. The whole line is drawn again in the highlight colours, clipped to it. A disabled edit keeps `COLOR_GRAYTEXT` there.
  - **Results.** `WM_PAINT`, `WM_PRINTCLIENT`, `WM_ERASEBKGND`, `WM_SETFONT` and `WM_DESTROY` answer 1.
- **Border.** `WM_NCPAINT` of `WS_EX_CLIENTEDGE` sends `WM_CTLCOLOREDIT`, draws the parent's background, sends `WM_CTLCOLORSTATIC`, then draws the theme's `EP_EDITBORDER_NOSCROLL` part. On a shown form this happens in Stage 520's synchronous pass, before `WM_WINDOWPOSCHANGED`.

## Still located diagnostics

- **The immediate redraw of a shown edit,** after a change or on `WM_SETFOCUS`. Windows leaves every pixel of that redraw opaque, with ClearType levels (57, 143, 230, 247) that `WM_PAINT`'s text doesn't produce. Probes on Windows ruled out GDI text on the window and uxtheme's buffered paint as the cause, so the path is not modeled yet. A hidden edit's redraw only asks the parent for colours, and works.
- **Password painting.** U+25CF is outside lane D's font snapshot.
- **Unsupported forms and input:**
  - multiline, centred or right-aligned edits, and edits without `WS_EX_CLIENTEDGE`
  - text wider than the edit (horizontal scrolling)
  - the clipboard and the mouse
  - Shift or Ctrl with keys, and arrows over a selection
  - undoing typing
  - restyling or re-margining a shown edit
  - fonts outside the snapshot
