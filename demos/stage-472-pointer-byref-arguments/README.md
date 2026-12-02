# Stage 472 · Pointers passed as byrefs

Run `npm run demo -- stage-472-pointer-byref-arguments` on Windows with the .NET 10 SDK, the x86
.NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the
last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

Part of #329's sweep: valid IL must never be reported as malformed (-1). `ref *p` passes an
unmanaged pointer where a managed byref parameter is expected. That is valid, unverifiable IL
(ECMA-335 III.1.8.1.2.3), and CoreLib's `Number.WriteTwoDigits` does it with
`Unsafe.CopyBlockUnaligned`. The call-shape check reported it as -1. The compiler's managed
locations are GC carriers with no native address, so a native-backed byref is a separate
capability. Until it exists, a pointer passed to a byref parameter, or a byref passed to a pointer
parameter, is a located -2 at the call.

The fixture is an ordinary net10.0 library:
- `PointerAsByrefRead` reads through `ref *p`.
- `PointerAsByrefWrite` writes through it.
- `CopyBlockToPointer` copies into a `stackalloc` buffer with `Unsafe.CopyBlockUnaligned`.

The CLR runs all three. The compiler reports each as -2 at the IL offset of the call. When
native-backed byrefs land, drop the `rejection` entries and compare the CLR results.
