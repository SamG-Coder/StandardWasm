# Stage 890 · Pointer-wrapper P/Invokes

Run `npm run demo -- stage-890-pointer-wrapper-pinvokes` on Windows with the .NET 10 SDK, the x86
.NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the
last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for #232's first stop on the combined run at
2172c31c. `Windows.Win32.PInvoke::LoadLibraryEx` (System.Windows.Forms.Primitives, MethodDef
0x060000D7) failed with status -2 at IL_0009, on every call.

IL_0009 is the call to the method's local `[DllImport("KERNEL32.dll")] LoadLibraryExW`. Its CsWin32
signature passes and returns the Foundation wrappers:

```csharp
HMODULE LoadLibraryEx(PCWSTR lpLibFileName, HANDLE hFile, LOAD_LIBRARY_FLAGS dwFlags)
```

`kernel32!LoadLibraryExW` is a bound host import (`Win32ModuleBinding.LoadLibrary`). The binding's
signature check accepted only CoreLib's raw form, `nint(char*, nint, uint)`. So `MethodShape` rejected
the CsWin32 method, and every call to it failed.

## What changed

`Win32ModuleBinding.MatchesSignature` accepts either form for `LoadLibraryExW`, word for word:
- **Result:** `HMODULE` (one native word).
- **Parameters:** `PCWSTR` (one native word), `HANDLE` (one native word), and the `uint` enum
  `LOAD_LIBRARY_FLAGS`, all checked by ABI shape and by name, as `GetProcAddress` already is.
- **CoreLib's raw form** still matches, because a raw native word is its own shape.

## Kernels

The fixture declares the wrappers in their WinForms namespaces (`Windows.Win32.Foundation`,
`Windows.Win32.System.LibraryLoader`) and the exact wrapper shape: `Marshal.SetLastSystemError(0)`, the
local P/Invoke, then `SetLastPInvokeError(GetLastSystemError())`. A trapping build (decision 0180)
runs `Probe.All` in Edge. It must return the x86 CLR's value without reaching a trap.

- **`UnknownLibrary`** (in `All`): a missing DLL returns a null `HMODULE`, and
  `Marshal.GetLastPInvokeError()` reports `ERROR_MOD_NOT_FOUND` (126), as on Windows.
- **`KnownLibraries`** (recorded by the oracle, not in `All`): `kernel32.dll` and `user32.dll` load
  and free.
  - The launch host's `LoadLibraryExW` serves only libraries a platform registers, and this stage's
    bare host registers none.
  - WinForms' `Control.CreateParams` throws if `comctl32.dll` can't be loaded. Registering
    comctl32 and uxtheme in the launch host is tracked on #232 (lane A).
