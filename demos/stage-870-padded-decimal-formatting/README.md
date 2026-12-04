# Stage 870 · Padded decimal formatting

Formatting an integer with a precision into a span (`value.TryFormat(span, out n, "D3")`, or an interpolated `{x:D3}` hole) reaches `Number.TryUInt32ToDecStr<char>(uint value, int digits, Span<char> destination, out int charsWritten)` or its ulong twin (#232, first JIT #1238, @0x22). The body pins `MemoryMarshal.GetReference(destination)` and writes the digits backwards through a pointer from `UInt32ToDecChars`, which this target can't lend a managed array to.

**Contract lowering.** `IntegerSpanFormatting` already replaced the precision-less overloads with their contract (`FormatDecimalIntoSpan`). The precision overload now takes the same path with the padded flag:
- the text is the value's decimal digits, zero-padded on the left to at least `digits` characters (`max(digits, CountDigits(value))`, as the body computes);
- if the text fits, it's copied to `destination[0..n)` with `charsWritten = n` and the result `true`;
- otherwise nothing is written, `charsWritten = 0` and the result is `false`.

Only the UTF-16 instantiation is lowered. `TChar = byte` keeps its body and its diagnostic.

`Probe.All` formats `int` values with "D3", "D8", "D2" (shorter than the value) and "D4" of zero, and checks spans too short for the padded text. It also formats `ulong.MaxValue` with "D22". The oracle also records interpolated `{x:D3}` holes, which `DefaultInterpolatedStringHandler.AppendFormatted<T>` reaches through a constrained `ISpanFormattable.TryFormat` call, a separate row. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-870-padded-decimal-formatting
```
