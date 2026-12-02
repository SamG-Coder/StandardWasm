# Stage 421 · Managed window procedures

Run `npm run demo -- stage-421-managed-window-procedures` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, with a self-hosted or natively built compiler (`STANDARDWASM_COMPILER_PATH`).

The Windows results are checked in as `oracle.json`, so a routine run opens no windows. To re-record them on Windows x86, run with `STANDARDWASM_RECORD_ORACLE=1`. The fixture creates only message-only windows (parent `HWND_MESSAGE`, style 0), which Windows never shows. The runner refuses a recording whose fixture sources or `operations.json` have since changed.

The fixture installs window procedures the way WinForms' `NativeWindow` and `NativeWindow.WindowClass` do ([decision 0125](../../docs/decisions/0125-retained-delegate-callbacks.md)):
- A CsWin32-shaped `WNDPROC` delegate is kept in a static field and converted with `Marshal.GetFunctionPointerForDelegate`. In Edge, the conversion returns a token that the host retains for the launch.
- The class procedure is a static method. `RegisterClassW` registers it, and `GetClassInfoW` returns the same pointer.
- The subclass procedure is an instance method, as `NativeWindow.Callback` is. `SetWindowLongW(GWL_WNDPROC)` installs it, and it chains with `CallWindowProcW` to the prior procedure, which falls back to `DefWindowProcW`.

The Windows x86 CLR runs the fixture's own exports against real user32. Edge compiles the same DLL and replays the 30 operations in `operations.json` through the Stage 74 host. It compares every result and every message each procedure saw:
- **Window creation.** Each window's `CreateWindowExW` delivers `WM_GETMINMAXINFO`, `WM_NCCREATE`, `WM_NCCALCSIZE` and `WM_CREATE` to the managed class procedure.
- **SendMessageW** returns the procedure's result. A send made inside a procedure to the other window returns through both levels.
- **PostMessageW** queues a message, and `PeekMessageW`/`DispatchMessageW` deliver it. A message posted during a dispatch is retrieved by the next one.
- **Subclassing.** `SetWindowLongW` returns the class pointer, and `GetWindowLongW` reads back the new one. The subclass procedure handles some messages, keeps instance state, and chains the others with `CallWindowProcW`, which can change `wParam`. Restoring the prior procedure returns the subclass pointer.
- **Pointer identity.** Converting the same delegate twice gives the same pointer. C# caches a static method group's delegate, so that includes a second conversion of the method group. Two delegates over the same instance method of different objects get different pointers.
- **A null delegate** raises `ArgumentNullException` with `ParamName` `d`.

Edge also checks, without a Windows counterpart:
- An exception that escapes a window procedure ends the launch with a trap. On Windows the CLR fail-fasts the process.
- `GetFunctionPointerForDelegate<T>` for a delegate with a `string` parameter is a -2 located at CoreLib's generic method.
- The untyped `GetFunctionPointerForDelegate(Delegate)` is a -2 located at CoreLib's QCall wrapper.

Not covered yet:
- Callbacks entered from the host outside an import (a `SetTimer` TIMERPROC, `webgpu.h` callbacks) need the decision 0057 export-entry wrapper.
- A suspending `GetMessageW` inside a window procedure. Modal loops inside procedures use `PeekMessageW`.
- The fixture writes `WNDCLASSW` through a `stackalloc` buffer. Field stores into an address-taken `WNDCLASSW` local, as `type.lpfnWndProc = ...; RegisterClassW(&type)`, are still a -2 when the stored value is a static field load (#380).
