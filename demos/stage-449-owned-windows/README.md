# Stage 449 · Owned windows

Run `npm run demo -- stage-449-owned-windows` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, after building the compiler (or set `STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows (owner direction on #329). To re-record them on Windows x86 with the same hidden windows, run with `STANDARDWASM_RECORD_ORACLE=1`. The runner refuses a recording whose fixture sources have since changed.

WinForms owns its dialogs, tooltips and owned forms. It creates them with `CreateWindowExW` and a non-child parent, and `Form.Owner` sets `GWLP_HWNDPARENT`. The fixture declares the entries with WinForms' CsWin32 shapes. With those shapes, `GetWindowLongW`, `SetWindowLongW` and `SetActiveWindow` bind as typed imports, which this stage adds.

The Windows x86 CLR runs 51 operations against windows that are never shown:
- owner O
- popup P1 and overlapped window V1, owned by O
- K, a child of O
- popup P2, created with K as its parent
- popup Q, owned by P1
- popup X, unowned

The procedure calls `DefWindowProcW` and logs these messages:
- `WM_NCCREATE` and `WM_CREATE` (`CREATESTRUCT.hwndParent`)
- `WM_DESTROY` and `WM_NCDESTROY`
- `WM_PARENTNOTIFY`
- `WM_WINDOWPOSCHANGING` and `WM_WINDOWPOSCHANGED`

Edge replays every operation, with the guest creating its windows through `CreateWindowExW`. The replay's procedure is a host library procedure that logs the same messages and returns the guest's `DefWindowProcW`. The comparison covers:

- **Creation.**
  - A non-child window created with a parent is owned. The owner is the parent's top-level window, so P2 is owned by O, while `CREATESTRUCT.hwndParent` keeps the parent as given.
  - An invalid parent fails with `ERROR_INVALID_WINDOW_HANDLE`.
- **Relations.**
  - `GetWindow(GW_OWNER)` gives the owner, and none for a child.
  - `GetParent` gives an owned popup's owner, none for an owned overlapped window, and the parent for a child.
  - `GetWindowLongW(GWLP_HWNDPARENT)` gives the owner or the parent, and 0 without an error for an unowned window.
  - `GetWindow(GW_ENABLEDPOPUP)` is NULL for hidden owned popups, enabled or not.
- **Z-order.**
  - A new window is placed at the top.
  - Activating a window restacks its whole ownership tree at the top. The window and the windows it owns come first, then the rest of the tree from its root, with each owned window directly above its owner.
  - Every window of the tree gets `WM_WINDOWPOSCHANGING` in that order (`SWP_NOACTIVATE` for all but the activated one). The windows that must move get `WM_WINDOWPOSCHANGED`.
  - `hwndInsertAfter` is the window's predecessor in that list, compared exactly, or the top in three cases: the first window; the activated window when it is the tree's root; and the first window after the activated window's subtree, when the rest of the tree doesn't move. This rule reproduces all five recorded activations, but tree shapes outside the recording are unverified.
- **Re-owning (`SetWindowLongW(GWLP_HWNDPARENT)`).**
  - Any other live window becomes the owner as given (a child is not resolved), and the previous owner is returned.
  - The window itself or an invalid HWND fails with `ERROR_INVALID_PARAMETER`.
  - NULL clears the owner but reports `ERROR_INVALID_WINDOW_HANDLE`.
- **Destruction.** `DestroyWindow` of an owner first destroys each owned window completely (`WM_DESTROY`, then `WM_NCDESTROY`, recursively), top of the z-order first. Then it destroys the owner and its children.

Values that differ only because of other applications' windows, which a browser page has none of, are normalized and counted (23):
- **Chain ends (9).** Windows' top-level chains continue into another application's window (recorded as "other"), while the launch's chains end.
- **Insert-after at the top (13).** `hwndInsertAfter` for the top of the z-order names the last topmost window, which belongs to another application. The launch has no topmost windows, so its top is 0 (`HWND_TOP`). This applies only to values recorded as "other". Every insert-after that names one of the app's own windows is compared exactly.
- **Already-top window (1).** An activated window that is already the launch's topmost window still rose above another application's window on Windows, so it got `WM_WINDOWPOSCHANGED`. In the launch, it doesn't move.

Separately, the oracle creates child K with `CreateWindowExW`, which sends 3 creation messages: K's `WM_NCCREATE` and `WM_CREATE`, and O's `WM_PARENTNOTIFY`. The host diagnoses guest `CreateWindowExW` of child windows, so the replay registers K from the host instead. Those 3 messages are counted, not compared. Everything after K's creation, including its destruction, is compared.

Documented, not recorded (both need shown windows):
- **Shown `GW_ENABLEDPOPUP`.** It returns the first shown, enabled, owned `WS_POPUP` window in z-order.
- **Minimizing an owner.** This hides its owned popups (`WM_SHOWWINDOW` with `SW_PARENTCLOSING`), and restoring shows them again. The host's `ShowWindow` doesn't minimize yet, so it is a diagnostic there.

Located diagnostics:
- **Re-parenting a child** with `SetWindowLongW(GWLP_HWNDPARENT)`.
- **Other `SetWindowLongW` indices** through the typed import.
- **Guest-created child windows** through `CreateWindowExW`.
