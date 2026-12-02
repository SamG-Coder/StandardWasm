// The BUTTON and STATIC system classes for the browser host (lane D2 of #329, decision 0156).
//
// Each class's window procedure is a host function that win32-host registers as an ordinary
// WNDPROC token (dynamicLibraries), and window-state registers the class as a system class
// (registerSystemClass). CreateWindowExW, GetClassInfoW, GetWindowLong(GWL_WNDPROC), subclassing
// with SetWindowLong and CallWindowProcW therefore treat it like any other window procedure. That
// is how WinForms drives these classes: it creates "BUTTON" or "STATIC", subclasses the window and
// forwards the messages it does not handle with CallWindowProcW.
//
// Measured on Windows 11 x86 inside the Common Controls 6 context that EnableVisualStyles activates
// (Stage 497, hidden controls under a hidden parent):
// - Styles are kept as given. BM_SETSTYLE replaces the low 16 bits.
// - WM_GETDLGCODE: DLGC_BUTTON | DLGC_UNDEFPUSHBUTTON (0x2020) for BS_PUSHBUTTON,
//   DLGC_BUTTON | DLGC_DEFPUSHBUTTON (0x2010) for BS_DEFPUSHBUTTON, DLGC_BUTTON for BS_OWNERDRAW;
//   DLGC_STATIC (0x100) for STATIC.
// - BM_GETSTATE: BST_PUSHED 4, BST_FOCUS 8 and BST_HOT 0x200, plus two tracking bits it reports
//   too: 0x20 while pressed by the mouse or Space, 0x40 while the mouse holds capture.
// - The left button presses: focus, capture, pushed. Moving outside clears pushed; releasing
//   inside clicks. Space presses and its release clicks; Enter does nothing. BM_CLICK sends the
//   button WM_LBUTTONDOWN and WM_LBUTTONUP at (0, 0), so it clicks even a disabled button.
// - A click is WM_COMMAND(MAKEWPARAM(id, BN_CLICKED), hwnd) to the parent. BS_NOTIFY adds
//   BN_SETFOCUS, BN_KILLFOCUS and BN_DOUBLECLICKED (a double click that does not press).
// - The first WM_MOUSEMOVE makes the button hot and sends WM_NOTIFY BCN_HOTITEMCHANGE
//   (HICF_ENTERING | HICF_MOUSE) to the parent.
// - BS_OWNERDRAW paints by sending WM_CTLCOLORBTN twice, then WM_DRAWITEM (ODT_BUTTON,
//   ODA_DRAWENTIRE, itemID 0xFF000000, the ODS_* state with ODS_NOACCEL | ODS_NOFOCUSRECT).
// - STATIC answers WM_NCHITTEST with HTTRANSPARENT unless SS_NOTIFY.
// Anything outside these (other button types, native themed painting) is a named error.

const WM_SETFOCUS = 0x0007, WM_KILLFOCUS = 0x0008, WM_ENABLE = 0x000a, WM_SETTEXT = 0x000c, WM_GETTEXT = 0x000d,
    WM_GETTEXTLENGTH = 0x000e, WM_PAINT = 0x000f, WM_SETFONT = 0x0030, WM_GETFONT = 0x0031, WM_DRAWITEM = 0x002b,
    WM_NOTIFY = 0x004e, WM_NCDESTROY = 0x0082, WM_NCHITTEST = 0x0084, WM_GETDLGCODE = 0x0087, WM_KEYDOWN = 0x0100,
    WM_KEYUP = 0x0101, WM_COMMAND = 0x0111, WM_CTLCOLORBTN = 0x0135, WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201,
    WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_CAPTURECHANGED = 0x0215, WM_MOUSELEAVE = 0x02a3,
    WM_PRINTCLIENT = 0x0318;
const BM_GETCHECK = 0x00f0, BM_SETCHECK = 0x00f1, BM_GETSTATE = 0x00f2, BM_SETSTATE = 0x00f3, BM_SETSTYLE = 0x00f4,
    BM_CLICK = 0x00f5;
const BST_PUSHED = 0x4, BST_FOCUS = 0x8, BST_HOT = 0x200, PRESSED = 0x20, CAPTURED = 0x40;
const BN_CLICKED = 0, BN_DOUBLECLICKED = 5, BN_SETFOCUS = 6, BN_KILLFOCUS = 7, BCN_HOTITEMCHANGE = -1249;
const HICF_MOUSE = 0x1, HICF_ENTERING = 0x10;
const BS_PUSHBUTTON = 0, BS_DEFPUSHBUTTON = 1, BS_OWNERDRAW = 0xb, BS_NOTIFY = 0x4000, BS_TYPEMASK = 0xf;
const DLGC_DEFPUSHBUTTON = 0x10, DLGC_UNDEFPUSHBUTTON = 0x20, DLGC_STATIC = 0x100, DLGC_BUTTON = 0x2000;
const SS_NOTIFY = 0x100, HTTRANSPARENT = -1, VK_SPACE = 0x20;
const ODT_BUTTON = 4, ODA_DRAWENTIRE = 1, ODS_SELECTED = 0x1, ODS_DISABLED = 0x4, ODS_FOCUS = 0x10,
    ODS_NOACCEL = 0x100, ODS_NOFOCUSRECT = 0x200;
const GWL_STYLE = -16, GWL_ID = -12;
const pageBytes = 65536;

const typeNames = ["BS_PUSHBUTTON", "BS_DEFPUSHBUTTON", "BS_CHECKBOX", "BS_AUTOCHECKBOX", "BS_RADIOBUTTON", "BS_3STATE",
    "BS_AUTO3STATE", "BS_GROUPBOX", "BS_USERBUTTON", "BS_AUTORADIOBUTTON", "BS_PUSHBOX", "BS_OWNERDRAW",
    "BS_SPLITBUTTON", "BS_DEFSPLITBUTTON", "BS_COMMANDLINK", "BS_DEFCOMMANDLINK"];

// context: { memory, windows, defWindowProc(hwnd, message, wparam, lparam), mouse (mouse-input's
// mouseState: setCapture, releaseCapture, getCapture) }.
// Returns [{ name, style, extraBytes, cursor, procedure(hwnd, message, wparam, lparam) }].
export function createSystemClasses({ memory, windows, defWindowProc, mouse }) {
    const memoryNow = () => windows.guestMemory?.() ?? memory;
    const fail = (name, problem) => Error("StandardWasm " + name + ": " + problem);

    // A guest scratch page for the structures notifications point at (NMHDR, DRAWITEMSTRUCT).
    // Nested sends get their own page, as CreateWindowExW's frames do.
    const frames = [];
    let depth = 0;
    function withFrame(body) {
        const frame = frames[depth] ??= memoryNow().grow(1) * pageBytes;
        depth++;
        try { return body(frame); } finally { depth--; }
    }
    const view = () => new DataView(memoryNow().buffer);
    const send = (hwnd, message, wparam, lparam) => windows.dispatchWindowMessage(hwnd, message, wparam | 0, lparam | 0) | 0;
    const parentOf = hwnd => windows.getWindowAttributes(hwnd)?.parent >>> 0;
    const style = hwnd => windows.getWindowLong(hwnd, GWL_STYLE, () => {}) >>> 0;
    const idOf = hwnd => windows.getWindowLong(hwnd, GWL_ID, () => {}) | 0;
    const clientSize = hwnd => {
        const [left, top, right, bottom] = windows.getWindowGeometry(hwnd)?.client ?? [0, 0, 0, 0];
        return [right - left, bottom - top];
    };
    const pointOf = lparam => [(lparam << 16) >> 16, lparam >> 16];

    // Text and font, shared by both classes (WM_SETTEXT, WM_GETTEXT, WM_GETTEXTLENGTH, WM_SETFONT,
    // WM_GETFONT).
    const fonts = new Map();
    function textMessage(hwnd, message, wparam, lparam) {
        switch (message) {
            case WM_SETTEXT: {
                let text = "";
                if ((lparam >>> 0) !== 0) for (let at = lparam >>> 0; ; at += 2) {
                    const unit = view().getUint16(at, true);
                    if (unit === 0) break;
                    text += String.fromCharCode(unit);
                }
                windows.setWindowTitle(hwnd, text);
                return 1;
            }
            case WM_GETTEXT: {
                const text = windows.getWindowTitle(hwnd) ?? "", capacity = wparam >>> 0, at = lparam >>> 0;
                if (capacity === 0 || at === 0) return 0;
                const count = Math.min(text.length, capacity - 1);
                const data = view();
                for (let i = 0; i < count; i++) data.setUint16(at + 2 * i, text.charCodeAt(i), true);
                data.setUint16(at + 2 * count, 0, true);
                return count;
            }
            case WM_GETTEXTLENGTH: return (windows.getWindowTitle(hwnd) ?? "").length;
            case WM_SETFONT: fonts.set(hwnd >>> 0, wparam >>> 0); return 0;
            case WM_GETFONT: return fonts.get(hwnd >>> 0) ?? 0;
        }
        return undefined;
    }

    // ------------------------------------------------------------------------------- BUTTON
    const buttons = new Map();   // hwnd -> state bits
    function notify(hwnd, code) {
        const parent = parentOf(hwnd);
        if (parent) send(parent, WM_COMMAND, (code << 16) | (idOf(hwnd) & 0xffff), hwnd);
    }
    function buttonType(hwnd) {
        const type = style(hwnd) & BS_TYPEMASK;
        if (type !== BS_PUSHBUTTON && type !== BS_DEFPUSHBUTTON && type !== BS_OWNERDRAW)
            throw fail("BUTTON", typeNames[type] + " buttons are not implemented");
        return type;
    }
    function setState(hwnd, bits) { buttons.set(hwnd >>> 0, bits); }
    const stateOf = hwnd => buttons.get(hwnd >>> 0) ?? 0;
    function release(hwnd) {
        const state = stateOf(hwnd);
        setState(hwnd, state & ~(PRESSED | CAPTURED | BST_PUSHED));
        if ((state & CAPTURED) && mouse.getCapture() === (hwnd >>> 0)) mouse.releaseCapture({ system: 0 });
    }
    function inside(hwnd, lparam) {
        const [x, y] = pointOf(lparam), [width, height] = clientSize(hwnd);
        return x >= 0 && y >= 0 && x < width && y < height;
    }
    function hot(hwnd) {
        const state = stateOf(hwnd);
        if (state & BST_HOT) return;
        setState(hwnd, state | BST_HOT);
        const parent = parentOf(hwnd);
        if (!parent) return;
        // NMBCHOTITEM: NMHDR (hwndFrom, idFrom, code), dwFlags.
        withFrame(frame => {
            const data = view();
            data.setUint32(frame, hwnd >>> 0, true);
            data.setUint32(frame + 4, idOf(hwnd) >>> 0, true);
            data.setInt32(frame + 8, BCN_HOTITEMCHANGE, true);
            data.setUint32(frame + 12, HICF_ENTERING | HICF_MOUSE, true);
            send(parent, WM_NOTIFY, idOf(hwnd), frame);
        });
    }
    function drawOwner(hwnd, hdc) {
        const parent = parentOf(hwnd);
        if (!parent) return;
        // Windows asks the parent for the button's brush twice before WM_DRAWITEM (measured).
        send(parent, WM_CTLCOLORBTN, hdc, hwnd);
        send(parent, WM_CTLCOLORBTN, hdc, hwnd);
        const state = stateOf(hwnd), [width, height] = clientSize(hwnd);
        const itemState = (state & BST_PUSHED ? ODS_SELECTED : 0) | (windows.isWindowEnabled(hwnd) ? 0 : ODS_DISABLED) |
            (state & BST_FOCUS ? ODS_FOCUS : 0) | ODS_NOACCEL | ODS_NOFOCUSRECT;
        withFrame(frame => {
            // DRAWITEMSTRUCT: CtlType, CtlID, itemID, itemAction, itemState, hwndItem, hDC, rcItem, itemData.
            const fields = [ODT_BUTTON, idOf(hwnd), 0xff000000 | 0, ODA_DRAWENTIRE, itemState, hwnd, hdc, 0, 0, width, height, 0];
            const data = view();
            fields.forEach((value, i) => data.setInt32(frame + 4 * i, value | 0, true));
            send(parent, WM_DRAWITEM, idOf(hwnd), frame);
        });
    }

    function buttonProcedure(hwnd, message, wparam, lparam) {
        const text = textMessage(hwnd, message, wparam, lparam);
        if (text !== undefined) return text;
        switch (message) {
            case WM_GETDLGCODE: {
                const type = buttonType(hwnd);
                return DLGC_BUTTON | (type === BS_PUSHBUTTON ? DLGC_UNDEFPUSHBUTTON : type === BS_DEFPUSHBUTTON ? DLGC_DEFPUSHBUTTON : 0);
            }
            case BM_GETSTATE: buttonType(hwnd); return stateOf(hwnd);
            case BM_SETSTATE: {
                buttonType(hwnd);
                const state = stateOf(hwnd);
                setState(hwnd, wparam ? state | BST_PUSHED : state & ~BST_PUSHED);
                return 0;
            }
            // Push buttons have no check state: BM_SETCHECK changes nothing and BM_GETCHECK is 0.
            case BM_GETCHECK: buttonType(hwnd); return 0;
            case BM_SETCHECK: buttonType(hwnd); return 0;
            case BM_SETSTYLE:
                windows.setWindowStyle(hwnd, ((style(hwnd) & 0xffff0000) | (wparam & 0xffff)) >>> 0);
                return 0;
            case BM_CLICK:
                buttonProcedure(hwnd, WM_LBUTTONDOWN, 0, 0);
                buttonProcedure(hwnd, WM_LBUTTONUP, 0, 0);
                return 0;
            case WM_SETFOCUS:
                setState(hwnd, stateOf(hwnd) | BST_FOCUS);
                if (style(hwnd) & BS_NOTIFY) notify(hwnd, BN_SETFOCUS);
                return 0;
            case WM_KILLFOCUS: {
                const state = stateOf(hwnd);
                if (state & PRESSED) release(hwnd);
                setState(hwnd, stateOf(hwnd) & ~BST_FOCUS);
                if (style(hwnd) & BS_NOTIFY) notify(hwnd, BN_KILLFOCUS);
                return 0;
            }
            case WM_LBUTTONDBLCLK:
                if (style(hwnd) & BS_NOTIFY) { notify(hwnd, BN_DOUBLECLICKED); return 0; }
                // fall through: without BS_NOTIFY a double click presses like a single one
            case WM_LBUTTONDOWN: {
                buttonType(hwnd);
                if (windows.getFocus() !== (hwnd >>> 0)) windows.setFocus(hwnd, () => {});
                if (!windows.hasWindow(hwnd)) return 0;
                mouse.setCapture({ system: 0 }, hwnd);
                setState(hwnd, stateOf(hwnd) | PRESSED | CAPTURED | BST_PUSHED);
                return 0;
            }
            case WM_MOUSEMOVE: {
                const state = stateOf(hwnd);
                if (state & CAPTURED) setState(hwnd, inside(hwnd, lparam) ? state | BST_PUSHED : state & ~BST_PUSHED);
                hot(hwnd);
                return 0;
            }
            case WM_LBUTTONUP: {
                const state = stateOf(hwnd);
                if (!(state & CAPTURED)) return 0;
                const click = (state & BST_PUSHED) !== 0 && inside(hwnd, lparam);
                release(hwnd);
                if (click) notify(hwnd, BN_CLICKED);
                return 0;
            }
            case WM_CAPTURECHANGED: {
                const state = stateOf(hwnd);
                if ((state & CAPTURED) && (lparam >>> 0) !== (hwnd >>> 0)) setState(hwnd, state & ~(PRESSED | CAPTURED | BST_PUSHED));
                return 0;
            }
            case WM_MOUSELEAVE: setState(hwnd, stateOf(hwnd) & ~BST_HOT); return 0;
            case WM_KEYDOWN: {
                if (wparam !== VK_SPACE) return 0;
                const state = stateOf(hwnd);
                if (!(state & PRESSED)) setState(hwnd, state | PRESSED | BST_PUSHED);
                return 0;
            }
            case WM_KEYUP: {
                if (wparam !== VK_SPACE) return 0;
                const state = stateOf(hwnd);
                if (!(state & PRESSED)) return 0;
                setState(hwnd, state & ~(PRESSED | BST_PUSHED));
                if (state & BST_PUSHED) notify(hwnd, BN_CLICKED);
                return 0;
            }
            case WM_ENABLE: return 0;
            case WM_PRINTCLIENT:
                if (buttonType(hwnd) === BS_OWNERDRAW) { drawOwner(hwnd, wparam); return 0; }
                throw fail("BUTTON", "native themed push-button painting is not implemented yet (decision 0156)");
            case WM_PAINT:
                if (buttonType(hwnd) === BS_OWNERDRAW) throw fail("BUTTON", "WM_PAINT of owner-draw buttons needs the window paint path (BeginPaint) and is not implemented yet");
                throw fail("BUTTON", "native themed push-button painting is not implemented yet (decision 0156)");
            case WM_NCDESTROY: buttons.delete(hwnd >>> 0); fonts.delete(hwnd >>> 0); return defWindowProc(hwnd, message, wparam, lparam);
        }
        return defWindowProc(hwnd, message, wparam, lparam);
    }

    // ------------------------------------------------------------------------------- STATIC
    function staticProcedure(hwnd, message, wparam, lparam) {
        const text = textMessage(hwnd, message, wparam, lparam);
        if (text !== undefined) return text;
        switch (message) {
            case WM_GETDLGCODE: return DLGC_STATIC;
            case WM_NCHITTEST: if (!(style(hwnd) & SS_NOTIFY)) return HTTRANSPARENT; break;
            case BM_GETSTATE: case BM_GETCHECK: return 0;
            case WM_PRINTCLIENT: case WM_PAINT:
                throw fail("STATIC", "native static painting is not implemented yet (decision 0156)");
            case WM_NCDESTROY: fonts.delete(hwnd >>> 0); break;
        }
        return defWindowProc(hwnd, message, wparam, lparam);
    }

    return [
        // CS_PARENTDC | CS_DBLCLKS | CS_HREDRAW | CS_VREDRAW, as comctl32 v6 registers them; cursor 0
        // means the arrow the window's WM_SETCURSOR default chooses.
        { name: "Button", style: 0x4000 | 0x0080 | 0x0008 | 0x0002 | 0x0001, extraBytes: 0, cursor: 0, procedure: buttonProcedure },
        { name: "Static", style: 0x4000 | 0x0080 | 0x0008 | 0x0001, extraBytes: 0, cursor: 0, procedure: staticProcedure }
    ];
}
