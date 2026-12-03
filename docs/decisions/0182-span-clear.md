# 0182 · `Span<T>.Clear()` on writable primitive spans

Status: proposed in #329 (Claude, swarm G1).

## Problem

CoreLib's `SearchValues.TryGetSingleRange<T>` takes a `Span<bool>`. The span is a stackalloc buffer
or a `bool[]`, sliced to the value range, and then cleared:

```csharp
Span<bool> seen = range <= 256 ? stackalloc bool[256] : new bool[range];
seen = seen.Slice(0, (int)range);
seen.Clear();                                   // IL 0xC8: ldloca.s 3; call Span<bool>::Clear
```

`Span<bool>` already has a representation: the writable byte span, where `bool[]` shares the byte
vector (#273). Its `Slice` was lowered, but `Clear` was not, so the `ldloca` was -2. That one site
stopped 1,216 reached WinForms methods, including `String.Equals`, the top census row.

## Rule

`Clear()` is lowered for the three writable primitive spans: `Span<byte>`/`Span<bool>` (bytes),
`Span<char>` and `Span<int>`/`Span<uint>`. The member must be exactly `instance void Clear()` on the
span instantiation that `ManagedReferenceSignatures` maps to that span type.

`Clear` only reads the descriptor, like `get_Length`. So the receiver address is replaced by a load
of the local, argument or field (`ldloca`, `ldarga` or `ldflda`), and the call becomes record 700
`SpanClear` ([view] → []). The fill writes to the backing storage that every copy of the descriptor
shares, so other views see the zeros, as on the CLR.
- **Default descriptor:** a null view is empty, so nothing happens.
- **Managed owner:** `array.fill` with zero over `[offset, offset + length)`. The range was
  checked against the owner when the descriptor was created or sliced.
- **Native view** (a null owner, in frames with native views): `memory.fill` with zero over
  `length << shift` bytes from the view's byte address. An invalid pointer faults, as it does in
  the CLR's `SpanHelpers.ClearWithoutReferences`. This doesn't invent a diagnosis.

`Clear` never throws on the CLR, so the record has no exception tags. Spans of references,
`Span<T>.Fill` and other element types stay located -2.

## Evidence

[Stage 560](../../demos/stage-560-span-clear/README.md) is an ordinary net10.0 library. It clears
stackalloc and array-backed `Span<bool>` slices (TryGetSingleRange's shape), an `int[]` slice, a
stackalloc `Span<int>`, a `char[]` slice, a default span, and a span parameter (`ldarga`). All
seven cases match the x86 CLR in Edge. In a single-method census probe, `String.Equals` now passes
TryGetSingleRange. Its next stop is `ProbabilisticWithAsciiCharSearchValues<T>..ctor` IL 0x2B, a
value-type `stfld` (G2/G7).
