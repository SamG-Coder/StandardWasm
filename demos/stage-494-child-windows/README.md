# Stage 494 · Child windows

Run `npm run demo -- stage-494-child-windows` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after building the compiler (or set `STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows (owner direction on #329). To re-record them on Windows x86 with the same hidden windows, run with `STANDARDWASM_RECORD_ORACLE=1`. The runner refuses a recording whose fixture sources have since changed.

Every WinForms control, Panel and UserControl is a `WS_CHILD` window. WinForms creates it with `CreateWindowExW`, passing the parent HWND and the control ID in `hMenu`. Before this stage the host rejected every such call with `ERROR_NOT_SUPPORTED` (inventory on #329). This stage covers child windows of guest-registered classes. System classes (`BUTTON`, `EDIT`, ...) are separate work.

The Windows x86 CLR runs 44 operations through the fixture against windows that are never shown: popup P and overlapped window F as parents, and children with WinForms' styles (`WS_VISIBLE`, `WS_CLIPSIBLINGS`, `WS_BORDER`, `WS_TABSTOP | WS_GROUP`), extended styles (`WS_EX_NOPARENTNOTIFY`, `WS_EX_CLIENTEDGE`, `WS_EX_STATICEDGE`, `WS_EX_CONTROLPARENT`), control IDs, a grandchild and `CW_USEDEFAULT`. The procedure calls `DefWindowProcW` and logs **every** message each window receives, with the structures it points to. Edge replays all of it, with the guest creating the windows, and compares each message exactly:

- **Creation.**
  - The child gets `WM_NCCREATE` and `WM_CREATE`. `CREATESTRUCT` carries the parent, the ID, and the position relative to the parent's client area.
  - `WM_NCCALCSIZE` receives the window rectangle in screen coordinates and takes 1, 2 or 1 pixels off each side for `WS_BORDER`, `WS_EX_CLIENTEDGE` and `WS_EX_STATICEDGE`.
  - `WM_SIZE`, then `WM_MOVE` (relative to the parent's client area).
  - `WM_PARENTNOTIFY(WM_CREATE, id)` goes to the immediate parent only, and not at all with `WS_EX_NOPARENTNOTIFY`.
  - A `WS_VISIBLE` child of a hidden parent gets `WM_SHOWWINDOW` and is still not visible.
  - There is no `WM_GETMINMAXINFO`. `CW_USEDEFAULT` makes the position and size 0.
  - No parent fails with `ERROR_TLW_WITH_WSCHILD` (1406). An invalid parent fails with 1400.
- **State.**
  - The style and extended style are stored as given.
  - `GWLP_ID` and `GWLP_HWNDPARENT` read back the ID and parent, and `GetParent` returns the parent.
  - `GetWindowRect` reports screen coordinates (inside a framed parent's client area too). `GetClientRect` reflects the edges.
- **Siblings.**
  - Children stack in creation order, first created on top (`GW_CHILD`, `GW_HWNDNEXT`, `GW_HWNDLAST`).
  - `SetWindowPos` restacks a child with `HWND_TOP`, `HWND_BOTTOM` or after a sibling. It sends `WM_WINDOWPOSCHANGING` and `WM_WINDOWPOSCHANGED` with Windows' flags.
- **Moving and sizing.**
  - `SetWindowPos` sends `WM_MOVE`, and `WM_NCCALCSIZE(TRUE)` with the edges when the size changes, in Windows' order.
  - Descendants move with their parent without messages.
- **Destruction.** `WM_UAHDESTROYWINDOW`, then `WM_PARENTNOTIFY(WM_DESTROY, id)` to the parent, `WM_DESTROY` down the tree, and `WM_NCDESTROY` children first.

The host's window handles now start at 2. HWND 1 is `HWND_BOTTOM` in `SetWindowPos`, and Windows never issues it.

Still located diagnostics:
- **Shown children.** A `WS_VISIBLE` child created inside a shown window, and `SetWindowPos` on a shown child. Both need child painting and `WS_CLIPCHILDREN`/`WS_CLIPSIBLINGS` clipping, which is the next milestone.
- **Unsupported styles.** Child styles outside the set above, such as `WS_CAPTION`, `WS_THICKFRAME`, scroll bars or `WS_EX_DLGMODALFRAME`. These return `ERROR_NOT_SUPPORTED`.
- **Top-level z-order.** Changes through `SetWindowPos`.
