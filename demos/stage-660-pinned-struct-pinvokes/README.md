# Stage 660 · Pinned struct parameters passed to P/Invokes

Run `npm run demo -- stage-660-pinned-struct-pinvokes` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is the struct amendment of [decision 0186](../../docs/decisions/0186-pinned-scalar-parameters.md), from lane C2 of #329. LibraryImport stubs and CsWin32's friendly overloads pin a `ref`, `in` or `out` struct parameter and pass its pointer to the P/Invoke:

```csharp
fixed (SystemTime* pointer = &systemTime) return FileTimeToSystemTime(fileTime, pointer) != 0;
```

Wasm GC storage has no linear address. The thunk receives a shadow-stack copy of exactly one `T`, which is published back to the managed location before any managed IL resumes. The WinForms discovery list (#232) has 24 such stops, among them `Interop.User32.GetMessageW` and `PInvokeCore.GetClientRect`.

The fixture is an ordinary net10.0 library. The x86 CLR runs it against the real kernel32 and ucrtbase. Edge runs each kernel with `scripts/native-imports.mjs` as the registry and must return the CLR's values:

- **`OutLocal`:** `out SystemTime` into a local, returned from inside the `fixed` block.
- **`InRoundTrip`:** an `in SystemTime` that the callee reads, with the unpin store after the call (LibraryImport's shape).
- **`WritesBeforeCall`:** managed field writes through the pinned location before the call, which the callee (`memcpy`) sees, as CsWin32's `SystemParametersInfo(ref HIGHCONTRASTW)` sets `cbSize`.
- **`ClassField`, `ArrayElement`:** the location is a class field or an array element. The neighbouring fields and elements are untouched.
- **`FailurePublishes`:** a failing call writes nothing, and the caller's value survives.

These stay a located -2:

- **`RejectEscapedPointer`:** the pinned pointer is also stored in a static.

Not covered yet: a pin that reaches the P/Invoke through a managed `SetLastError` wrapper (CsWin32's `GetClientRect`), and generic `ref T` pins.
