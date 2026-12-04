# Stage 842 · MemoryMarshal.Read<T> widths

Run `npm run demo -- stage-842-memory-marshal-read-widths` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

BinaryReader reads a `.resources` header through `MemoryMarshal.Read<T>(ReadOnlySpan<byte>)`. Its body is
`Unsafe.ReadUnaligned<T>(ref MemoryMarshal.GetReference(source))`, and with `T` closed to `short`, `int`, `long`, `float`
or `double` that reached the `Unsafe.ReadUnaligned` placeholder (Stage 840's stop, #232). `StaticByteIntrinsics` closed
`!!0` only to `char` and `byte`.

`ReadUnaligned<T>(byte&)` now lowers for every fixed-width scalar. The `ReadStaticUInt16` record gains widths:
- 6: two bytes, sign-extended (`short`);
- 8: eight bytes (`long`, `ulong`);
- 12: four bytes reinterpreted as `float`;
- 13: eight bytes reinterpreted as `double`.

`int` shares `uint`'s 4-byte read. Each value is assembled from little-endian bytes of the byte location at any
alignment, or loaded from linear memory for a native view.

[Fixture](Fixture/Kernels.cs) kernels read a `byte[]` through spans at odd offsets: `short` and `ushort` (both signs),
`int`, `uint`, `long`, `ulong`, `float`, `double` and `TryRead<short>`. Node and Edge must match the x86 CLR's 9 results,
as a trapping build that fires no trap.
