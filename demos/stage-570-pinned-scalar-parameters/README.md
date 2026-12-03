# Stage 570 · Pinned scalar byref parameters passed to P/Invokes

Run `npm run demo -- stage-570-pinned-scalar-parameters` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

CoreLib's LibraryImport stubs pin `ref`/`out` scalar parameters and pass the pointer to the
P/Invoke: `fixed (int* p = &value) return __PInvoke(..., p);`. Examples are
`Interop.Globalization.GetLocaleInfoInt`, `Kernel32.GetProcessTimes` and `Ole32.CoGetContextToken`.
Their `int32& pinned`, `int64& pinned` and `native int& pinned` locals were rejected at method
level. [Decision 0186](../../docs/decisions/0186-pinned-scalar-parameters.md) lends the native
callee the location for exactly that call:

- **Array element or address-taken local:** a shadow-stack copy of the owner's suffix from the
  element, written back as soon as the call returns.
- **Class or struct field:** a copy of exactly that field, written back through the field.

Only a pointer that reaches one P/Invoke argument in straight-line code is accepted. Anything
else stays a located -2.

The fixture is an ordinary net10.0 library with `[LibraryImport]` declarations of the x86
kernel32 exports `InterlockedExchangeAdd`, `InterlockedCompareExchange64` and
`InterlockedExchange`, plus `GetProcessTimes` and `GetProcessWorkingSetSize`. The source generator emits the same stub shape as in CoreLib. Each callee
returns the old value and writes a new one, so every kernel observes both directions. The x86 CLR
runs the fixture against the real kernel32. Node and Edge run it with host entries implementing
those exports over memory 0. They must return the CLR's values for each kernel:

- `LocalCell`, `UnsignedLocal`, `RepeatedCalls`: an address-taken `int`/`uint` local.
- `ArrayElement`, `LastArrayElement`: `int[]` elements. The other elements stay intact.
- `ClassField`, `StructField`: a field, with its neighbours unchanged.
- `WideLocalExchanged`, `WideLocalUnchanged`, `WideArrayElement`, `WideClassField`: `long` cells.
- `NativeLocal`, `NativeClassField`: `nint` cells.
- `SeveralWideOuts`, `SeveralNativeOuts`: several pinned arguments of one call, with
  `GetProcessTimes` (four `out long`) and `GetProcessWorkingSetSize` (two `out nint`, one into a
  field). Only relations are returned, so the machine's values and the host's fixed ones agree.

`RejectEscapingPointer` (a pinned parameter's pointer stored to a static) must be diagnosed (-2).
