# Stage 759 · LibraryImport stubs of hosted Win32 functions

Run `npm run demo -- stage-759-library-import-win32-stubs` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

`Microsoft.Win32.SystemEvents` declares its Win32 calls with `[LibraryImport]`. The source generator emits an inner
`DllImport` stub (for example `<GetModuleHandle>g____PInvoke|1_0`) whose module is spelled `kernel32.dll` or
`user32.dll`. WinForms' CsWin32 declarations spell the same modules `KERNEL32.dll` and `USER32.dll`. The Win32 host
binding (`Win32ModuleBinding`) compared module names byte for byte, so SystemEvents' stubs became `native:` imports and
threw `EntryPointNotFoundException`. The first was `GetModuleHandleW` in `SystemEvents.Initialize`.

Windows resolves module names without case. `NativeImports.Find` now compares `.dll` module names that way, so every
host member binds whichever generator wrote the stub. QCall and Unix library names still compare exactly. The
raw-signature gate of `GetWindowThreadProcessId` also accepts `int(nint, int*)` beside CsWin32's
`uint(HWND, uint*)`, since both carry the same native words.

[App](App/Program.cs) declares four stubs in SystemEvents' spelling. Each kernel sets one exit-code bit:

| Bit | Kernel |
| --- | --- |
| 1 | `GetModuleHandleW(null)` is not zero |
| 2 | `GetCurrentThreadId()` is not zero |
| 4 | `RegisterWindowMessageW` returns the same message in 0xC000–0xFFFF twice |
| 8 | `GetWindowThreadProcessId(0)` returns 0 with `ERROR_INVALID_WINDOW_HANDLE` through `SetLastError` |

No kernel creates a window, so the x86 CLR runs the published apphost directly. Edge runs the same project through
`scripts/winforms-traps.mjs --app`. Both must exit with 15.

Audit of SystemEvents 10.0.10, by hosted entry point:

- **Bound only by the case fix:** `GetModuleHandleW`, `GetProcAddress` (both stubs), `GetCurrentThreadId`,
  `CreateWindowExW`, `RegisterClassW`, `GetClassInfoW` and `RegisterWindowMessageW`.
- **Bound by the case fix plus the signed-DWORD gate:** `GetWindowThreadProcessId`.
- **Already bound, through explicit lowercase fallbacks:** `IsWindow`, `GetProcessWindowStation` and
  `GetUserObjectInformationW`.
- **Still `native:` imports, because the shape differs from the host member:**
  - SystemEvents' plain `SetWindowLongW`/`SetWindowLongPtrW` (no `SetLastError`, mapping 0x101), where the host member
    captures the error (0x140);
  - `SetClassLongW` (mapping 0x101, where the host expects 0x100);
  - `LoadLibraryW` (the host binds `LoadLibraryExW`).
- **CsWin32 imports** in WinForms, Primitives and Private.Windows.Core already used the host's spelling, so they are
  unchanged.
