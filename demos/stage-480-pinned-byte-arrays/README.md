# Stage 480 · Pinned byte arrays across P/Invokes

Run `npm run demo -- stage-480-pinned-byte-arrays` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Lane D2 reported on #275 that `fixed (byte* p = array)` before a P/Invoke was a -2. WinForms and
System.Drawing pin buffers this way before native calls. The fixture is an ordinary
netstandard2.0 library built as C# 7.3, which pins through an element reference
(`ldelema uint8; stloc <pinned uint8&>`) rather than the array local.

On current main the element pin itself already works: decision 0105's copy pin with write-back. What
still failed was a pin that is live across a P/Invoke. The alias proof scans every callee's IL, and a
P/Invoke has none. It is now accepted when its signature has no array, byref, object or generic
instance parameter (decision 0105's `SafeSignature`). The native code can then reach the pinned data
only through a pointer the caller passes, which is the pinned copy, and the unpin copies that copy
back into the array.

Cases:
- **ReadThroughPin, WriteThroughPin:** read and write through the pointer, then read the array back.
- **NullAndEmpty:** a null and an empty array pin to null.
- **PassToCallee:** a managed callee writes through the pointer.
- **AcrossPInvoke:** `CoTaskMemAlloc`/`CoTaskMemFree` P/Invokes inside the `fixed` block, copying
  through native memory. Those entries are served by the module heap (decision 0138), so the stage
  needs no host import.

All five match the x86 CLR in Edge. On main, `AcrossPInvoke` was a located -2.
