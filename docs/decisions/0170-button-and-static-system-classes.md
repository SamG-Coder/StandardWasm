# 0170 · The BUTTON and STATIC system classes

Status: proposed by lane D2 of #329 (Claude), assigned by the coordinator. Lane C3 agreed the
class-registration seam on #329. It builds on C3's Stage 494 child windows (#483), decision 0121 (the
Common Controls 6 activation context) and decision 0125 (uxtheme).

## Problem

No WinForms control could be created: system classes such as BUTTON and STATIC failed with
ERROR_CANNOT_FIND_WND_CLASS (1407). WinForms creates "BUTTON" and "STATIC", subclasses each window
with `SetWindowLongW(GWL_WNDPROC)` and passes unhandled messages to the original procedure with
`CallWindowProcW`.

## Decision

- **System classes in `window-state.mjs`** (C3's file; additive, with C3's agreement):
  - `registerSystemClass(name, fields)` registers a global class with an atom from the usual range.
  - `findClass` falls back to system classes for any hInstance after the instance's own classes,
    case-insensitively.
  - `GetClassInfoW` covers them.
  - Superclassing a system class through `SetClassLong(GCL_WNDPROC)` is a named error.
- **Host window procedures as ordinary WNDPROC tokens:** `win32-host.mjs` registers each class's
  procedure in a per-host `dynamicLibraries` library. Creation, `GetWindowLong(GWL_WNDPROC)`,
  subclassing and `CallWindowProcW` therefore work unchanged. `useNativeRegistry` connects the
  launch's gdi32, user32 and uxtheme entries for painting.
- **`system-classes.mjs`** holds BUTTON and STATIC. Unhandled messages go to user32-host's typed
  `DefWindowProcW`.
- **Defaults the classes need from their parent's `DefWindowProcW`**, each in a small module that
  both default paths call:
  - `control-colors.mjs` (`defaultControlMessage`): `WM_COMMAND`, `WM_NOTIFY`, `WM_DRAWITEM`,
    `WM_CTLCOLOR*`, and `WM_ERASEBKGND`/`WM_PRINTCLIENT` for a class without a background brush.
  - `ui-state.mjs`: `WM_NOTIFYFORMAT`, `WM_QUERYUISTATE`, `WM_CHANGEUISTATE` and
    `WM_UPDATEUISTATE`.
- **Class queries:** `window-class-queries.mjs` adds `GetClassNameW` and `GetClassLongW` over the
  class state win32-host publishes (`windows.useClassState`).

## Measured rules

Windows 11 x86, hidden controls under a hidden parent, inside the activated Common Controls 6
context that `EnableVisualStyles` creates (Stages 497, 498 and 499).

### Classes

- BUTTON is CS_GLOBALCLASS | CS_PARENTDC | CS_DBLCLKS | CS_HREDRAW | CS_VREDRAW (0x408B). STATIC is
  0x4088.
- Both have 4 window-extra bytes, the arrow cursor and no background brush. Their names are "Button"
  and "Static".

### BUTTON

- **Creation:** the button sends its parent `WM_NOTIFYFORMAT(NF_QUERY)` and `WM_QUERYUISTATE`, then
  sends itself `WM_CHANGEUISTATE(UIS_INITIALIZE)`.
  - The first child initializes the top-level keyboard-cue state, which hides focus and accelerator
    cues.
  - Later children inherit that state.
- **Styles** are kept as given. `BM_SETSTYLE` replaces the low word.
- **`WM_GETDLGCODE`:** 0x2020 for a push button, 0x2010 for a default button, 0x2000 for owner-draw.
- **State** (`BM_GETSTATE`): pushed 4, focus 8, hot 0x200, plus 0x20 while pressed and 0x40 while
  the mouse holds capture.
- **Clicks:**
  - A press takes capture, then focus. Moving outside unpushes the button; releasing inside clicks.
  - Space presses and its release clicks. Enter and characters do nothing.
  - `BM_CLICK` sends the button `WM_LBUTTONDOWN` and `WM_LBUTTONUP` at (0, 0), so it clicks even a
    disabled button.
- **Notifications:**
  - `WM_COMMAND(MAKEWPARAM(id, BN_CLICKED), hwnd)`.
  - `BS_NOTIFY` adds BN_SETFOCUS, BN_KILLFOCUS and BN_DOUBLECLICKED. A double click then doesn't
    press.
  - Hot tracking sends `BCN_HOTITEMCHANGE`: HICF_ENTERING | HICF_MOUSE on the first move, and
    HICF_LEAVING | HICF_MOUSE on `WM_MOUSELEAVE`.
- **Owner-draw painting:**
  - `WM_CTLCOLORBTN` twice, then a fill with that brush.
  - Then `WM_DRAWITEM` with ODT_BUTTON, ODA_DRAWENTIRE, itemID 0xFF000000, and the ODS_* state with
    ODS_NOACCEL | ODS_NOFOCUSRECT.
- **Themed push-button painting:**
  1. `DrawThemeParentBackground`: `WM_ERASEBKGND`, then `WM_PRINTCLIENT(PRF_CLIENT)` to the parent.
  2. `WM_CTLCOLORBTN` and a fill with that brush.
  3. `NM_CUSTOMDRAW` at CDDS_PREERASE and CDDS_PREPAINT. dwItemSpec is the control ID, and the
     CDIS_* states are selected, disabled, focus and hot.
  4. `BP_PUSHBUTTON` in PBS_DISABLED, PRESSED, HOT, DEFAULTED or NORMAL.
  5. The text in the state's TMT_TEXTCOLOR, centred in the content rectangle, transparent, with
     prefixes hidden.
  Focus changes nothing visible while cues are hidden.

### Check boxes, radio buttons and group boxes (Stage 499)

- **Creation:** like push buttons, but without `WM_CHANGEUISTATE(UIS_INITIALIZE)`. Created first under
  a fresh parent, they leave its keyboard-cue state alone.
- **`WM_GETDLGCODE`:** 0x2000 for check boxes, 0x2040 (DLGC_BUTTON | DLGC_RADIOBUTTON) for radio
  buttons, 0x100 (DLGC_STATIC) for a group box.
- **Check state:** `BM_GETSTATE` includes the check bits.
  - Two-state types take any non-zero `BM_SETCHECK` as checked. Three-state types keep 0, 1 or 2.
  - Push buttons and group boxes ignore `BM_SETCHECK` and report 0.
  - On `BS_AUTORADIOBUTTON`, `BM_SETCHECK` adds or removes WS_TABSTOP with the check. It doesn't
    touch the button's siblings.
- **Clicks** always send BN_CLICKED. Before it:
  - `BS_AUTOCHECKBOX` toggles, and `BS_AUTO3STATE` cycles unchecked, checked, indeterminate.
  - `BS_AUTORADIOBUTTON` sends `BM_SETCHECK(0)` to the siblings of its `WS_GROUP` group that answer
    DLGC_RADIOBUTTON, then checks itself.
  - `BS_CHECKBOX` and `BS_RADIOBUTTON` change nothing.
  - A press takes capture before focus. A radio button that gains focus unchecked without holding
    capture (keyboard navigation, `SetFocus`) sends BN_CLICKED but stays unchecked.
- **Check and radio painting:**
  1. `DrawThemeParentBackground`, then `WM_CTLCOLORSTATIC` and a fill with that brush.
  2. `NM_CUSTOMDRAW` at CDDS_PREERASE and CDDS_PREPAINT, with CDIS_SHOWKEYBOARDCUES plus selected,
     disabled and hot.
  3. The 13×13 `BP_CHECKBOX` or `BP_RADIOBUTTON` glyph at the left edge, centred vertically. States
     come in blocks of four (normal, hot, pressed, disabled) for unchecked, checked and
     indeterminate.
  4. The text from x 16, centred vertically on one line, in the theme's text colour where the
     state defines one (disabled), else the DC's colour.
- **Group-box painting:** `WM_CTLCOLORSTATIC`, then `DrawThemeParentBackground`, and no custom draw.
  The interior stays unpainted.
  - The `BP_GROUPBOX` frame runs from half the caption height to the bottom.
  - The caption's text sits at x 9, on the `WM_CTLCOLORSTATIC` brush widened by 2 pixels on each
    side and below.
  - Enabled and disabled are pixel-identical.

### STATIC
### STATIC

- `WM_GETDLGCODE` is DLGC_STATIC.
- `WM_NCHITTEST` is HTTRANSPARENT unless SS_NOTIFY.
- **Painting:**
  - The `WM_CTLCOLORSTATIC` brush fills the client area.
  - The text wraps (DT_WORDBREAK | DT_EXPANDTABS) with SS_LEFT, SS_CENTER or SS_RIGHT alignment.
  - Prefixes are hidden unless SS_NOPREFIX.
  - A disabled static draws its text aliased, in COLOR_3DHILIGHT one pixel down and right, then in
    COLOR_3DSHADOW in place.

### DefWindowProc defaults

- **`WM_CTLCOLORBTN`, `STATIC`, `DLG` and `MSGBOX`:** text COLOR_WINDOWTEXT, background
  COLOR_3DFACE, and the COLOR_3DFACE brush returned.
- **`WM_CTLCOLOREDIT` and `LISTBOX`:** the same with COLOR_WINDOW. The background mode is
  untouched.
- **`WM_NOTIFYFORMAT`:** NFR_UNICODE.
- **`WM_COMMAND`, `WM_NOTIFY`, `WM_DRAWITEM` and `WM_PRINTCLIENT`:** 0. `WM_ERASEBKGND` without a
  class brush is 0 too.

## Named errors

- **BUTTON types** `BS_USERBUTTON`, `BS_PUSHBOX`, split buttons and command links. Also painting a
  check box or radio button with `BS_LEFTTEXT`, an alignment, `BS_PUSHLIKE`, `BS_MULTILINE`, an image
  or `BS_FLAT`.
- **STATIC types** other than text.
- **Messages:**
  - Custom-draw results other than CDRF_DODEFAULT.
  - `WM_PAINT` (the BeginPaint path).
  - `WM_CTLCOLORSCROLLBAR`.
  - `WM_ERASEBKGND` with a class brush.
  - UI-state actions other than set, clear and initialize.

## Why owner-draw first

WinForms' default Button, CheckBox and RadioButton (FlatStyle.Standard) create BUTTON with
BS_OWNERDRAW and paint themselves. They still rely on the native procedure for capture,
BN_CLICKED, keyboard clicks, state, dialog codes, text and font. Native painting serves
`FlatStyle.System`. A default Label is not STATIC at all.
