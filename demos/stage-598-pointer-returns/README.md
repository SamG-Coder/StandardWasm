# Stage 598 · Pointers returned as byrefs

Run `npm run demo -- stage-598-pointer-returns` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

The WinForms trapping build (#232, decisions 0180 and 0196) stopped at a -1 (malformed) at the
`ret` of CoreLib's `Overlapped.GCHandleRef`. That method computes an address from a
`NativeOverlapped*` and returns it as `ref GCHandle`. C# emits the same shape for
`static ref int Deref(int* p) => ref *p;`, which compiles to `ldarg.0; ret` with a `ref int` return.
That is valid but unverifiable IL (ECMA-335 III.1.8.1.2.3). `StackDepths` already treats a native
pointer passed as a byref argument as unsupported (`PointerByrefMix`); a `ret` of one now gets the
same located -2 instead of -1, so a trapping build traps the method.

Cases, an ordinary netstandard2.0 library built as C# 7.3 with unsafe code:
- **ManagedReturn:** a `ref int` to an array element, written through, matches the x86 CLR in Edge.
- **PointerReturn:** `ref Deref(&value)` is a located -2 at `Deref`'s `ret`. On main it was a -1
  there.
