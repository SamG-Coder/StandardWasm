# Stage 472 · Pointers passed as byrefs

Run `npm run demo -- stage-472-pointer-byref-arguments` on Windows with the .NET 10 SDK, the x86
.NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the
last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

Part of #329's sweep: valid IL must never be reported as malformed (-1). `ref *p` passes an
unmanaged pointer where a managed byref parameter is expected. That is valid, unverifiable IL
(ECMA-335 III.1.8.1.2.3), and CoreLib's `Number.WriteTwoDigits` does it with
`Unsafe.CopyBlockUnaligned`. The call-shape check reported it as -1. The compiler's managed
locations are GC carriers with no native address, so a native-backed byref is a separate
capability. Until it exists, a pointer passed to a byref parameter, a byref passed to a pointer
parameter, or a byref of one element type passed to a byref parameter of another, is a located -2
at the call. Storing a byref parameter into a pinned local, which is `fixed (T* p = &refParameter)`,
is a located -2 at that `stloc`, for the same reason. That shape is the P/Invoke wrapper pattern:
`SystemParametersInfo` with a `NONCLIENTMETRICSW`, which `Control.DefaultFont` reaches, or
CoreLib's `GetCurrentProcessorNumberEx`. Those wrappers write the struct through the managed
reference while it is pinned, so a copy pin would not be exact without an alias proof.

The fixture is an ordinary net10.0 library:
- `PointerAsByrefRead` reads through `ref *p`.
- `PointerAsByrefWrite` writes through it.
- `CopyBlockToPointer` copies into a `stackalloc` buffer with `Unsafe.CopyBlockUnaligned`.
- `CopyBlockBetweenArrays` passes two array element addresses (`ldelema`) to the same method's
  `ref byte` parameters.
- `PinnedByrefParameter` calls `Fill(ref Metrics)`, which pins its parameter, writes one field
  through the managed reference and another through the pointer.

The CLR runs all five. Since Stage 808, a native pointer passed to a writable `ref int` parameter
is a location with a null owner, and the module turns on native views so the callee reads and
writes the address. `PointerAsByrefRead` and `PointerAsByrefWrite` therefore compare the CLR
results (42 and 7). A Release build keeps the `stackalloc` address on the evaluation stack only
(`localloc; dup; call Bump`), so a caller that uses `localloc` turns native views on even when no
local or parameter holds a pointer. The other three cases are still -2 at the IL offset of the
call or store. When their native-backed byrefs land, drop their `rejection` entries.
