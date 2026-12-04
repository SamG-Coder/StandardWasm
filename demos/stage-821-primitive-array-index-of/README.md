# Stage 821 · Array.IndexOf over primitive arrays

Run `npm run demo -- stage-821-primitive-array-index-of` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft
Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at it.

Lane A's Array.IndexOf row, and the one remaining gap in Stage 820 (`ICollection<int>.Contains` over `int[]`):
`Array.IndexOf(new[] { 4, 5, 6 }, 6)` threw at run time. For a bitwise-equatable `T`, `Array.IndexOf<T>` searches with
`SpanHelpers.IndexOfValueType(..., Unsafe.BitCast<T, int>(value), ...)`, and the packed char path uses
`BitCast<char, short>`. `CoreScalarBitCast` lowered only float↔integer reinterpretations. Every other closed
`BitCast<TFrom, TTo>` compiled CoreLib's body, `ReadUnaligned<TTo>(ref As<TFrom, byte>(ref source))`, whose
`Unsafe.As` is a PlatformNotSupportedException placeholder. That broke `List<T>.Contains`/`IndexOf` and
SZArrayHelper's `Contains`/`IndexOf` over those arrays too.

`CoreScalarBitCast` now also lowers these pairs:

- **Same storage** (int/uint, long/ulong, nint/nuint, bool/byte, char/ushort): the body returns its argument, because
  the Wasm value already holds the same bits.
- **Equal-width narrow pairs of opposite signedness:** the CLI conversion of that width (`conv.i1`, `conv.u1`,
  `conv.i2`, `conv.u2`), which reinterprets the low bits exactly.

Unequal widths and value types keep CoreLib's body, as before.

The x86 CLR runs the same DLL as the oracle. Node and Edge must return its 10 results:

- `Array.IndexOf` over `int`, `uint`, `long`, `ulong` and `char`, including misses, `￿` and a start/count range;
- `List<int>.Contains` and `IndexOf`;
- `ICollection<int>.Contains` over `int[]`, and `Array.AsReadOnly` with `IndexOf` and `Contains`;
- direct `Unsafe.BitCast` between `int`/`uint`, `char`/`short` and `short`/`ushort`.

Not covered here: `Array.IndexOf` over `byte`, `sbyte`, `bool`, `short` and `ushort` arrays still stops earlier, at
`MemoryMarshal.GetArrayDataReference<T>`. That method is lowered only for the int, long and char vectors (lane G's -2 for
other elements), and needs byte and Int16 locations through `Unsafe.Add`.
