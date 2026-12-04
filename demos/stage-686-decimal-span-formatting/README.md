# Stage 686 · Decimal span formatting

Run `npm run demo -- stage-686-decimal-span-formatting` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-compiles milestone (#329, #232). It covers integer formatting into a span, which `StringBuilder.Append(int)`, string interpolation and `int.TryFormat` all reach.

## The trap

`Int32`, `UInt32`, `Int64` and `UInt64.TryFormat`, with the default format and a non-negative value, call CoreLib's `Number.TryUInt32ToDecStr<char>(uint value, Span<char> destination, out int charsWritten)`, or its `ulong` twin.

That body pins `MemoryMarshal.GetReference(destination)` into a pinned local (IL_001A) and hands the end pointer to a managed callee, `UInt32ToDecChars`, which writes the digits backwards through it. This target cannot lend a managed char array to managed pointer code, so the whole method was a located -2. After [Stage 673](../stage-673-constrained-span-formattable/README.md) made the `ISpanFormattable.TryFormat` call itself compile, every integer format stopped there.

## The lowering

`DecimalSpanFormatting` recognizes a call to either writer with `TChar = char` in the closed instantiation. The UTF-8 instantiation keeps its body. The call is replaced by its contract, the `FormatDecimalIntoSpan` record: `[uint or ulong value, Span<char> destination, out int charsWritten] -> [bool]`.
1. The invariant decimal text is built by decision 0104's digit loop (`EnumFormattingWasm.FormatDecimal`), as `int.ToString()` already is.
2. It is copied with `TryCopyTo`'s semantics (`CharacterSpanCopyWasm`, Stage 621).
3. When the digits fit: they go to `destination[0..n)`, `charsWritten = n`, and the result is true.
4. Otherwise nothing is written to the destination, `charsWritten = 0`, and the result is false, as the CLR body does (IL_0033).

`charsWritten` is stored through its managed `Int32` cell with the same code as `stind.i4`.

Negative values take `Number.TryNegativeInt32ToDecStr`, which uses the culture's negative sign and is still a separate trap. These kernels format non-negative values only.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`). Each kernel formats into a `char[]` filled with `#`, and digests the result, `charsWritten` and every char of the buffer. A write past the digits, or a partial write on failure, changes the digest.

| Kernel | Values |
| --- | --- |
| `Int32Values` | 7, `int.MaxValue`, 0 |
| `ExactAndShort` | 12345 into exactly 5 chars, and into 4 (false, 0, buffer unchanged) |
| `UInt32Values` | `uint.MaxValue`, 4000000000, through a generic `T : ISpanFormattable` (Stage 673's path; a direct `call UInt32::TryFormat` needs a UInt32 receiver cell, lane G1b's) |
| `Int64Values` | `long.MaxValue`, 9000000000, and 11 digits into 10 chars |
| `UInt64Values` | `ulong.MaxValue`, 10 into exactly 2 chars, through the same generic helper |

A destination that is a slice of a larger array goes through the same view copy as `TryCopyTo` (Stage 621 covers slices). A kernel for it here would need `AsSpan(start, length)` or `Span.Slice` into a call argument, which are lane G1's sites.

The runner uses trapping builds (decision 0180), because `TryFormatInt32` also contains the negative branch. Each build must have no method trap in the fixture, and in Edge each kernel must match the x86 CLR without reaching a trap.
