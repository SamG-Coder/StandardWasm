# Stage 688 · Hex span formatting

Run `npm run demo -- stage-688-hex-span-formatting` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-compiles milestone (#329, #232). It covers the startup trap at `Number.TryInt32ToHexStr` @47, and `TryInt64ToHexStr` @46: hex formatting into a span, which `"X"`/`"x"` formats and their precisions reach.

## The trap

`Int32.TryFormat` and `Int64.TryFormat` with a hex format call `Number.TryInt32ToHexStr<char>(int value, char hexBase, int digits, Span<char> destination, out int charsWritten)`, or its `long` twin. As in [Stage 686](../stage-686-decimal-span-formatting/README.md), the body pins `MemoryMarshal.GetReference(destination)` (IL_002F). It then passes the end pointer to `Int32ToHexChars`, a managed callee that writes nibbles backwards through it. The whole method was a located -2.

## The lowering

The call lowers to its contract, `FormatHexIntoSpan` in `IntegerSpanFormatting`, for `TChar = char`:
- **Length:** `digits` is clamped to at least 1, and the text has `n = max(digits, hex digit count of the value as unsigned)` characters.
- **Characters:** they're written from the end, `nibble + '0'` below 10 and `nibble + hexBase` otherwise, exactly as `Int32ToHexChars` writes them.
- **Copy:** the text is copied with Stage 686's tail (`TryCopyTo` semantics). If it fits: the digits are written, `charsWritten = n`, and the result is true. Otherwise: nothing is written, `charsWritten = 0`, and the result is false.

The decimal and hex lowerings share the identification and the copy.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`). Each kernel formats into `char[]` buffers filled with `#`, and digests the results, the counts and every buffer char.

| Kernel | Formats |
| --- | --- |
| `Int32Formats` | `0xBEEF` with "X", `0x2A` with "x8", `-2` with "X" (`FFFFFFFE`), 0 with "X2" |
| `ShortPrecisionAndShortDestination` | `0x12345` with "X2" (no truncation), and into 4 chars (false, 0, unchanged) |
| `Int64Formats` | `long.MinValue` with "X", `0x1234567890` with "x16", `-1L` with "x" |

The runner uses trapping builds (decision 0180), as Stage 686 does. Each kernel must match the x86 CLR in Edge without reaching a trap. Before this change, each stopped at the `TryInt32ToHexStr` IL_002F trap.
