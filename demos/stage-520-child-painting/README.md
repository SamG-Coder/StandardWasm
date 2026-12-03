# Stage 520 · Child-window painting and clipping

Run `npm run demo -- stage-520-child-painting` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after building the compiler (or set `STANDARDWASM_COMPILER_PATH`).

Part of #329 lane C3, [decision 0166](../../docs/decisions/0166-child-window-painting.md). Before this stage, a WinForms form with controls couldn't be shown. A `WS_VISIBLE` child inside a shown window, `WS_CLIPCHILDREN` with visible children, and `InvalidateRect` on a window with children were all located diagnostics. Now a shown form paints itself and its BUTTON, STATIC and guest children, and the pixels match Windows exactly.

## Recorded on a private desktop

This stage has to show windows. The oracle (`Oracle/Program.cs`) moves its thread to a desktop made with `CreateDesktop` in the current window station before the fixture creates any window. It never calls `SwitchDesktop`, so nothing appears on the input desktop, the taskbar or Alt+Tab, and no user input reaches the windows (owner direction on #329). The results are checked in as `oracle.json`, so a routine run opens no windows. To re-record on Windows x86, run with `STANDARDWASM_RECORD_ORACLE=1`.

The fixture (`Fixture/ChildPainting.cs`) runs `operations.json`, using the CsWin32 shapes WinForms declares:
- create forms and children, show them with `SW_SHOWNOACTIVATE`, invalidate and hide them, and create and destroy children while they're shown
- pump the queue with `PeekMessageW`, then `TranslateMessage` and `DispatchMessageW`
- capture a form's client area with `GetDC`, `BitBlt` and `GetDIBits`

The guest classes log every message they receive, with BeginPaint's `PAINTSTRUCT` and each `WINDOWPOS`. The pump logs every message it retrieves, so paint order shows for the system classes too. Edge replays all 145 operations through the Stage 74 host and compares every result, log entry and pixel. The pixels are stored as runs.

There are three scenarios:
- **A WinForms-styled popup** (`WS_CLIPCHILDREN | WS_CLIPSIBLINGS`) with a themed push button and a label (comctl32 v6, Segoe UI 9 pt). The form paints a band under the controls.
- **A popup without `WS_CLIPCHILDREN`.** It has three overlapping guest panels, one with `WS_CLIPSIBLINGS`, and a button.
- **A framed form with WinForms' Form styles**, a button and a label.

## What the recording fixed

- **Paint order.** `WM_PAINT` goes to a window before its children, and to children top of the z-order first.
- **Invalidation.**
  - `InvalidateRect` on a window also invalidates its visible children under the area, unless the window has `WS_CLIPCHILDREN`. A `WS_CLIPCHILDREN` window's own update region leaves its visible children out.
  - A child invalidated through its parent always erases. It also gets `WM_NCPAINT` in its `BeginPaint`: wParam 1 when its whole window rectangle is invalid, a region otherwise. The caller's erase flag doesn't change this.
- **Clipping.**
  - The update region isn't clipped by siblings. `BeginPaint`'s DC and `rcPaint` are.
  - A window whose invalid part is entirely covered still gets `WM_PAINT`, with an empty `rcPaint` and no `WM_ERASEBKGND`.
  - DCs are clipped to the ancestors' client areas. `WS_CLIPSIBLINGS` removes higher visible siblings, and `WS_CLIPCHILDREN` removes visible children. `CS_PARENTDC` (BUTTON, STATIC) uses the parent's client area.
  - `BitBlt` from a window DC reads the children's pixels too.
- **Showing a top-level window.** `WM_NCPAINT` and `WM_ERASEBKGND` are sent synchronously, before `WM_WINDOWPOSCHANGED`.
  - A framed window asks for its icons once, during that first `WM_NCPAINT`: `WM_GETICON` with `ICON_SMALL2`, then `ICON_SMALL`, then `ICON_BIG`.
  - A framed window's first show also posts it `WM_DWMNCRENDERINGCHANGED(TRUE)`.
- **Showing or hiding a child inside a shown window.** This includes creating a `WS_VISIBLE` child and destroying a visible one.
  - The area the child covers (its window rectangle less the higher siblings it clips) is invalidated in the parent and the parent's other children.
  - The parent erases that area before `WM_WINDOWPOSCHANGED`.
  - Children are erased in the same pass only under a `WS_CLIPCHILDREN` parent. Otherwise they erase in their own `BeginPaint`, after the parent has painted under them.
  - A `WS_CLIPCHILDREN` parent isn't invalidated under a child that appears.
- **Creating and destroying.**
  - A `WS_VISIBLE` child created inside a shown window gets `WM_SHOWWINDOW`, then `WM_WINDOWPOSCHANGING` (`0x57`), its synchronous paint and `WM_WINDOWPOSCHANGED`.
  - `DestroyWindow` hides a visible child with `ShowWindow(SW_HIDE)` after `WM_PARENTNOTIFY`. It hides a visible top-level window with `SWP_HIDEWINDOW` and no `WM_SHOWWINDOW`.
- **Defaults.**
  - `DefWindowProc(WM_ERASEBKGND)` fills the clip region with the class brush and returns 1.
  - `DefWindowProc(WM_PRINTCLIENT)` draws nothing, even with a class brush: a themed button's corners show only the parent's erase.
  - A push button's and a static's `WM_PAINT` draws what `WM_PRINTCLIENT` prints, with the same parent messages.

## Still located diagnostics

- `SetWindowPos` that moves or sizes a visible child. It would have to repaint the area it uncovers.
- `WM_PAINT` of BUTTON types other than push buttons (not recorded yet).
- Top-level z-order through `SetWindowPos`, and paint order among several dirty top-level windows after activation.
- `WM_NCPAINT` with a partial region in a launch without the GDI host.
