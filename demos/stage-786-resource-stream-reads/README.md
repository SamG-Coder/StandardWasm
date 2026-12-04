# Stage 786 · Reading resource streams

Run `npm run demo -- stage-786-resource-stream-reads` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft
Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at it.

`System.Drawing.Icon(Stream)` reads its image from the manifest resource stream that Stage 783 opens: an
`UnmanagedMemoryStream` over the module's resource bytes in linear memory. Every `Stream.Read` lands in
`UnmanagedMemoryStream.ReadCore`, which copies into the caller's span with
`SpanHelpers.Memmove(ref MemoryMarshal.GetReference(buffer), ref *(_mem + position), (nuint)n)`. `WriteCore` copies the
other way. That is valid but unverifiable IL: a native `byte*` passed as `ref byte`. Compiled as written,
`SpanHelpers.Memmove` (its Block64 copies) has no representation. So ReadCore was -2 at IL 108, and under decision 0180
the whole method became a trap: every read threw.

CoreLib's own calls to `SpanHelpers.Memmove(ref byte, ref byte, nuint)` and `Buffer.Memmove<byte>` now become `ByteMove`
(`CoreByteMoves`, the byte counterpart of `CoreCharacterMoves`).

- **Operands.** Each one is a byte location or a native address. A byte location is a `byte[]` element, or a native
  view's address when its owner is null. A `ref byte` returned by a call is typed `StaticByteLocation`; both location
  kinds share one layout. A native address becomes the null-owner location. At least one operand must be a location,
  so two native addresses stay -2.
- **Copy.** `ByteMoveWasm` copies byte by byte: `i32.load8_u`/`i32.store8` for linear memory, `array.get_u`/`array.set`
  for a `byte[]`. It copies backward when the destination lies after the source in the same storage, so overlapping
  ranges move as memmove does.
- **Failures.** A null location throws NullReferenceException. A nonzero length at address 0 traps, the CLR's access
  violation (decision 0060). Any other owner fails the `byte[]` cast and traps, never a guessed byte.

The kernels compile with run-time traps (decision 0180), as the WinForms startup does. Node and Edge must return the x86
CLR's 5 results:

- `Read(byte[], 0, 64)` of the whole 29-byte resource, hashed;
- `Read` into an offset of a larger array;
- `Read(Span<byte>)` in 5-byte stackalloc chunks;
- `Seek(-6, End)` then `Read`;
- `Write` then `Read` through an `UnmanagedMemoryStream` over stackalloc'd memory.

The same runner fails on the compiler before this change.

Not covered here: `Stream.CopyTo` rents its buffer from `ArrayPool<byte>.Shared`, and `SharedArrayPool<T>.Rent` @72 is
a separate startup row (lane A).
