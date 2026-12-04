# Stage 698 · Byte sequence comparison

`MemoryExtensions.SequenceCompareTo` over byte spans reaches `SpanHelpers.SequenceCompareTo(ref byte, int, ref byte, int)`. Its scalar tail calls `Byte.CompareTo` on `Unsafe.AddByteOffset(ref first, i)`, a byte receiver through a managed location (#232, @610). This was -2.

**Byte receivers.** A call to one of `Byte`'s CoreLib instance methods now passes its receiver as the byte's `WritableByteLocation` cell. This is the same direct-receiver ABI that Int32 (Stage 250), Int64 (Stage 650) and Boolean, Single and Double (Stage 704) use. `Byte`'s bodies read `this` only with `ldind.u1`, which the cell admits. Constrained calls on `byte` use the same cell.

`Probe.All` calls `Byte.CompareTo`, `Equals` and `GetHashCode` on array elements and on a local. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

**Span comparisons** (lane C3b, the current culture's `IcuLocaleData.SearchCultureName`) are now in `All` too:
- Equal spans, spans that differ at the first or last byte, prefixes in both directions, empty spans, and two 70-byte spans that differ near the end.
- A `stackalloc`'d span compared with an array's.
- `SequenceEqual` of a span against itself, and of 19-byte spans, equal and unequal, from managed and native storage.

Four changes enable them:
- **`ref byte` narrowing:** `GetReference<byte>`'s writable byte location narrows to `ref byte`'s read-only `StaticByteLocation` (`SignatureTypes.Assignable`).
- **Byte receivers:** `Byte`'s receiver is that read-only location. Its bodies only read `this`.
- **Native byte views:** reads through a `StaticByteLocation`, including the two- and four-byte `ReadUnaligned` forms, follow a native byte view's null owner to linear memory.
- **Lowered intrinsics:** `Unsafe.AreSame` and `ReadUnaligned<nint|nuint>(ref byte)` (`SpanHelpers.LoadNUInt`) are lowered.

```sh
npm run demo -- stage-698-byte-sequence-compare
```
