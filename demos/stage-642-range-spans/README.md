# Stage 642 · Spans of value-type elements

Run `npm run demo -- stage-642-range-spans` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib's `FrameworkName..ctor` does `Span<Range> ranges = stackalloc Range[4]` and splits its argument
into it with `MemoryExtensions.Split` (#593, from lane G's list on #232). Spans existed only for
primitive and reference elements, so the `stloc` of that span was a located -2.

[Decision 0211](../../docs/decisions/0211-value-element-spans.md) gives `Span<T>` of a managed-layout
value type its own span type:

- **Owner:** `T[]`'s cell vector (decision 0067).
- **Conversions:** `T[]` converts to it, and `stackalloc T[n]`, consumed only by the span constructor,
  becomes a fresh vector of `n` default cells.
- **`get_Item`:** gives the same element cell as `ldelema T`, so writes through it are seen by every
  copy of the span, and a value read (`ldobj`) is an independent copy.

The fixture is an ordinary net10.0 library:

- **ArrayRanges, StackRanges:** store `Range` values (`new Range(1, 4)`, `2..^1`, `..`) into a span
  over a `Range[]` and over `stackalloc`. A span parameter folds `GetOffsetAndLength` of each
  element, called on the element cell.
- **StackDefault:** a stackalloc'd span reads as zeroed ranges.
- **ReadElement:** copies an element out by value, overwrites the element, and reads both.

All four match the x86 CLR in Edge.

The other cases still stop at a located -2 that isn't about value spans, and the runner checks it:

- **SplitArray, SplitStack, SplitOverflow:** `MemoryExtensions.Split(ReadOnlySpan<char>, Span<Range>,
  char, StringSplitOptions)` gets past its `ReadOnlySpan<string>` and `ValueListBuilder<int>` with
  [Stage 647](../stage-647-string-spans/README.md), and past the separator `ProbabilisticMap` with
  [Stage 655](../stage-655-split-separator-sets/README.md), and past the span substring search with
  [Stage 665](../stage-665-span-substring-search/README.md), and past `SharedArrayPool<int>.Return`. It stops at
  the `MemoryMarshal.GetArrayDataReference` body [CoreLib, MethodDef 31670, IL_0001], a span-internals body
  (#232, G1's row). Until Stage 801 (2cfa26e0) it stopped earlier, at the `Unsafe.As<TFrom, TTo>` placeholder
  [33647, IL_0000]. Stage 801 compiled SharedArrayPool's `Interlocked.Exchange<bool>`, so the strict build now
  gets further before its first -2.
- **FrameworkNameParse, FrameworkNameProfile:** `FrameworkName..ctor` now compiles its whole body:
  its `Span<Range>` (IL_0029), the element reads and, with Stage 644, `span[ranges[i]]` (IL_006c).
  It gets past `MemoryExtensions.Contains` with [Stage 652](../stage-652-span-contains/README.md) and
  stops at `Ordinal.EqualsIgnoreCase_Scalar` [CoreLib, MethodDef 14333, IL_000e], lane A's
  `Unsafe.AddByteOffset` site.
