# Stage 647 · `ReadOnlySpan<string>`

Run `npm run demo -- stage-647-string-spans` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

`MemoryExtensions.Split(ReadOnlySpan<char>, Span<Range>, char)` [CoreLib MethodDef 6685] starts with a
default `ReadOnlySpan<string>` (#593, after [Stage 642](../stage-642-range-spans/README.md)). Spans of
strings had no representation, so its `initobj` was a located -2.

[Decision 0213](../../docs/decisions/0213-string-spans.md) gives `ReadOnlySpan<string>` its own span type.
The owner is `string[]`'s vector, so element reads give strings. The `SplitCore` closure also
needed two more span forms:

- **Another span's `Length` in a `Slice` argument:** `String.MakeSeparatorList` slices with
  `index + separator.Length`.
- **`Span<int>` to `ReadOnlySpan<int>`:** `ValueListBuilder<int>.AsSpan()` converts its span, which
  may be a native view of `stackalloc int[128]`.

The fixture is an ordinary net10.0 library:

- **DefaultEmpty:** `default` is empty.
- **OverArray, Slices:** read the elements of a span over a `string[]` and of its slices.
- **SeesArrayStores:** a store into the array is seen through the span.
- **NullArray:** a null `string[]` converts to the empty span.
- **OutOfRange:** an index past the end throws `IndexOutOfRangeException`.
- **RangeConstructor, RangeChecks:** `new ReadOnlySpan<string>(array, start, length)`, the form
  `String.JoinCore` uses [CoreLib 2598, IL_0035]. A bad range throws `ArgumentOutOfRangeException`, and a
  null array admits only `(0, 0)`.
- **ValueRangeConstructor:** the same constructor on a `Span<Range>` local, initialized in place
  (`ldloca; ...; call .ctor`). A store through it is seen in the array.

All ten match the x86 CLR in Edge, as does JoinEdges below.

Four cases still stop at a located -2, and the runner checks it:

- **SplitRanges** (`MemoryExtensions.Split` with a char), **SplitStrings** (`String.Split(string[],
  ...)`) and **SplitChar** (`"a,bb,,ccc".Split(',')`): all get past every span site, including
  `ValueListBuilder<int>`. SplitChar's trapping build runs `Split` to the CLR's value in Edge (Stage 657).
- **The stops:** SplitRanges gets past `SharedArrayPool<int>.Return` and stops at the
  `MemoryMarshal.GetArrayDataReference` body [CoreLib MethodDef 31670, IL_0001]. It stopped at the
  `Unsafe.As<TFrom, TTo>` placeholder [33647, IL_0000] until Stage 801 (2cfa26e0) compiled SharedArrayPool's
  `Interlocked.Exchange<bool>`, which takes the strict build further first. SplitStrings and
  SplitChar stop at `Ordinal.EqualsIgnoreCase_Scalar` [14333, IL_000e]. Earlier stops were removed by
  [Stage 655](../stage-655-split-separator-sets/README.md) (decision 0216, the separator `ProbabilisticMap`)
  and [Stage 665](../stage-665-span-substring-search/README.md) (`SpanHelpers.IndexOfChar` [7910, IL_0001]).
- **JoinStrings** (`string.Join` over a whole array and over part of it): strictly, it stops in
  `Join(string, string[], int, int)`'s argument checks at `Ordinal.EqualsIgnoreCase_Scalar` [CoreLib 14333,
  IL_000e] (Stage 470's site). A decision 0180 trapping build runs it to the CLR's value in Edge without
  reaching a trap.

`String.JoinCore(ReadOnlySpan<char>, ReadOnlySpan<string?>)` writes its result through
`ref Unsafe.Add(ref result._firstChar, n)` and `Span<char>(ref char, int)`, which have no representation
here. Calls to it inside CoreLib are lowered (`JoinStringSpans`, `StringSpanJoinWasm`) to the same result,
as decision 0104 lowers `String.Concat(string[])`. With no values it gives `String.Empty`. One value is
returned itself, or `String.Empty` if it's null. Otherwise null values count as empty, the separator goes
between every two values, and a zero total gives `String.Empty`. The separator is read unit by unit, so a
native character view works too. A total above `Int32.MaxValue` traps where the CLR throws
`OutOfMemoryException`; no engine can hold the inputs that would reach it.

`String.Concat(ReadOnlySpan<string?>)` (C# 13 `params` spans) has the same body without a separator, and its
retry path was a located -2 [CoreLib 2573, IL_00d5]. Calls to it are lowered the same way: CoreLib's own
calls, and `MemberRef` calls from any assembly.

- **ConcatSpans:** covers single-value identity, all-empty input and nulls. **ConcatOperands** is a control
  case; five `+` operands compile to `Concat(string[])` here. Both match the x86 CLR in Edge.
- **JoinEdges:** covers single-value identity, the empty and all-empty cases, null values, a `char`
  separator and a separator with a non-ASCII unit and a surrogate pair. It compiles strictly and matches
  the x86 CLR in Edge.
