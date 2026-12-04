# Stage 722 · ulong digit tables

`ulong.ToString()` counts digits with `FormattingHelpers.CountDigits(ulong)` (#232, first JIT #1791, @0x1f). It reads a ulong table straight out of RVA data: `Unsafe.Add(ref MemoryMarshal.GetReference(RuntimeHelpers.CreateSpan<ulong>(field)), index)`, then `ldind.i8`.

- **ulong tables:** `StaticPrimitiveSpans` already turned `CreateSpan` over `int`, `uint` and `long` data into a static span. A `ulong` table now shares the `long` layout.
- **Reads through the reference:** `GetReference(table); <index>; Unsafe.Add(ref, index); ldind`, directly after the table, is the element read `table[index]`. `UnsafeCalls` may already have lowered `Unsafe.Add` to `OffsetLocation`, and both forms are accepted. The index may be a native integer.
- **Bounds:** `Unsafe.Add` doesn't check the index, but the element read does. An index outside the table therefore throws instead of reading past it. CountDigits' index comes from `Log2` and always stays inside its table.

`Probe.All` formats 0, 9, 10, powers of two and `ulong.MaxValue`. It also reads an ordinary library's constant ulong table the same way. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-722-ulong-digit-tables
```
