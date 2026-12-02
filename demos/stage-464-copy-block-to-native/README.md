# Stage 464 · Block copies into linear memory

Run `npm run demo -- stage-464-copy-block-to-native` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib's `Number.WriteTwoDigits<TChar>` copies a digit pair with
`Unsafe.CopyBlockUnaligned(ref *(byte*)ptr, ref Unsafe.Add(ref GetTwoDigitsBytesRef(...), offset), count)`.
The destination is the caller's native buffer, and the source is CoreLib's static digit data (#273).
The compiler lowers `CopyBlockUnaligned(ref byte, ref byte, uint)` (record 475) for a native destination
with either a native source (`memory.copy`) or a static-data source (a byte loop). It lowers
`Unsafe.Add<byte>(ref byte, nint/nuint)` as a byte offset into the static data.

- **StaticToNative:** four bytes from a `"…"u8` static into a `stackalloc` buffer.
- **StaticOffset:** WriteTwoDigits' shape, `Unsafe.Add` by a `nuint` offset, then a two-byte copy.
- **NativeToNative:** between two `stackalloc` buffers.
- **ZeroLength:** a zero-byte copy leaves the destination unchanged.
- **ManagedDestination:** a managed `byte[]` destination is not linear memory, so the call stays a
  located -2.

All four results and the diagnostic match the CLR.
