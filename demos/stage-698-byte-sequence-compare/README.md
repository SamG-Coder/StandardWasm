# Stage 698 · Byte sequence comparison

`MemoryExtensions.SequenceCompareTo` over byte spans reaches `SpanHelpers.SequenceCompareTo(ref byte, int, ref byte, int)`. Its scalar tail calls `Byte.CompareTo` on `Unsafe.AddByteOffset(ref first, i)`, a byte receiver through a managed location (#232, @610). This was -2.

**Byte receivers.** A call to one of `Byte`'s CoreLib instance methods now passes its receiver as the byte's `WritableByteLocation` cell. This is the same direct-receiver ABI that Int32 (Stage 250), Int64 (Stage 650) and Boolean, Single and Double (Stage 704) use. `Byte`'s bodies read `this` only with `ldind.u1`, which the cell admits. Constrained calls on `byte` use the same cell.

`Probe.All` calls `Byte.CompareTo`, `Equals` and `GetHashCode` on array elements and on a local. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

The oracle also records span comparisons: equal spans, spans that differ at the first or last byte, prefixes in both directions, empty spans, and two 70-byte spans that differ near the end. They are not in `All` yet. Generic `MemoryExtensions.SequenceCompareTo<byte>` reaches `MemoryMarshal.GetReference<byte>`, whose `ref byte` result has no writable form for a byte span. Stage 659 keeps byte span references read-only (`StaticByteLocation`).

```sh
npm run demo -- stage-698-byte-sequence-compare
```
