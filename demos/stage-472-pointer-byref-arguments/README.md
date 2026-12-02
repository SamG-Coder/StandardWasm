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

The CLR runs all five. The compiler reports each as -2 at the IL offset of the call or store. When
native-backed byrefs land, drop the `rejection` entries and compare the CLR results.
