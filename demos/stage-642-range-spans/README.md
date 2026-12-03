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

Two cases still stop at a located -2 that isn't about value spans. The runner checks both locations:

- **SplitArray, SplitStack, SplitOverflow:** `MemoryExtensions.Split(ReadOnlySpan<char>, Span<Range>,
  char, StringSplitOptions)` [CoreLib, MethodDef 6685, IL_000f] initializes a default
  `ReadOnlySpan<string>` for `SplitCore`. Spans of strings have no representation yet.
- **FrameworkNameParse, FrameworkNameProfile:** `FrameworkName..ctor` now passes its `Span<Range>`
  (IL_0029) and the element read, and stops at [CoreLib, MethodDef 19845, IL_006c]. C# lowers
  `span[ranges[0]]` there: the `ReadOnlySpan<char>`'s address stays on the stack while the range is
  read, then `dup; get_Length; Index.GetOffset; Slice`.

Both remain on #593.
