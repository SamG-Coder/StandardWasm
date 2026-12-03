# 0167 · The EDIT system class

Status: accepted for lane C3 of #329 (Claude), number assigned by the coordinator. Stage 521 is the evidence. It builds on decision 0170 (the BUTTON and STATIC seam), decision 0166 (child painting) and decision 0125 (uxtheme).

## Problem

WinForms' TextBox is the system EDIT class. The browser host had no EDIT, so the reference form couldn't create one. Lane D2 confirmed that BUTTON and EDIT are the only system classes the reference form needs.

## Decision

- **Where it lives.** `edit-class.mjs` holds a single-line EDIT. `system-classes.mjs` registers it with BUTTON and STATIC, using the same helpers. Subclassing, `CallWindowProcW` and the class queries treat it like the other system classes.
- **Behaviour.** It follows Windows' recorded behaviour; Stage 521's README lists it.
  - Text, selection and undo.
  - Limits.
  - Margins, with the kerned character positions used by `EM_POSFROMCHAR`/`EM_CHARFROMPOS`.
  - Notifications.
  - The focus handlers and the caret (Stage 447's caret).
  - Painting, and the themed `WS_EX_CLIENTEDGE` border.
- **Data recorded on Windows rather than derived.**
  - **Font margins.** `tools/EditFontMargins` writes `edit-font-margins.json`: the margins `WM_SETFONT` gives each of the 144 fonts in lane D's font snapshot. They depend on glyph bearings the snapshot doesn't hold, not on the control's size. A font outside the table is a named error.
  - **Theme.** `tools/GdiThemes` now also records the Edit class: `EP_EDITTEXT`, and `EP_EDITBORDER_NOSCROLL` checked against its nine-grid model. BUTTON's records are unchanged.
    - The check skips EDIT rectangles smaller than their sizing margins, because uxtheme draws those differently from BUTTON's; the EDIT class raises an error for them instead.
- **Defaults drawn as recorded.**
  - **Default background.** It is opaque and in `EP_EDITTEXT`'s fill colour. It is drawn as that colour composited at full alpha, through lane D's `composite`. That part's border doesn't show.
  - **Text.** It is placed with `DrawTextW`'s kerning (lane D, Stage 383) and drawn with `ExtTextOutW` and explicit advances.
- **Seams this adds.**
  - **Non-client DC for children.** `display-context.mjs` gets `getWindowDC`: a DC over a child's non-client area (`window-surfaces.mjs` `childFrameDC`), for the border.
  - **Parent background through a window DC.** uxtheme's `DrawThemeParentBackground` offsets the DC by the child's client origin. The border moves the window DC's viewport by the edge width first.

## Still diagnosed

- **The immediate redraw of a shown edit** (after a change, or on `WM_SETFOCUS`). Windows' pixels for it are fully opaque, and its ClearType edges include levels 230 and 247. GDI text on a shown window (through `GetDC` or `BeginPaint`, probed on Windows) leaves alpha 0 with the levels 0, 57, 102, 143, 182, 219 and 255, as `WM_PAINT`'s text does, and uxtheme's buffered paint keeps alpha 0 too, so neither explains it. This is the next step for typing into a shown TextBox. It may need lane D's renderer.
- **Password painting:** U+25CF isn't in the font snapshot.
- **Unsupported forms and input:** multiline and aligned edits, edits without a client edge, horizontal scrolling, the clipboard, the mouse, Shift and Ctrl combinations, arrows over a selection, undoing typing, and restyling, re-margining or re-fonting a shown edit.

## Evidence

Stage 521: 411 operations on Windows x86 (.NET 10.0.10, Windows 10.0.26300) match in Edge. They cover:
- every result, and every message the form and two subclassed edits receive
- thirteen pixel-exact `WM_PRINTCLIENT` prints:
  - selections inside and at the end of the text
  - parent brushes
  - read-only and disabled edits
  - three heights
- a shown TextBox captured through `GetDC` and `BitBlt`, themed border included
