# Stage 665 · Span substring search

`MemoryExtensions.IndexOf<char>(ReadOnlySpan<char>, ReadOnlySpan<char>)` finds the first occurrence of one character span in another. `String.MakeSeparatorList` uses it for every string separator of `String.Split(string[], …)`. Its generic body reinterprets the spans in `SpanHelpers.IndexOfChar` (`Unsafe.As<char, short>`). That was a located -2 at [CoreLib 7910, IL 0x01], the Split stop after [Stage 655](../stage-655-split-separator-sets/README.md).

The call is now lowered at the call site, next to `SequenceEqual`, `StartsWith`, `EndsWith` and `SequenceCompareTo` (`CharacterSpanCompareWasm.IndexOf`). It does what `SpanHelpers.IndexOf(ref char, int, ref char, int)` does with ordinal UTF-16 comparison:

- the first start whose units all match;
- 0 for an empty value;
- -1 when the value never occurs, including when it is longer than the source.

Either view may be managed or native.

This .NET 10 library searches for a value:

- at the start, in the middle and at the end;
- that is missing, or empty in an empty or a non-empty source;
- that is longer than the source;
- after a partial match that restarts one unit later;
- that is the whole source;
- made of units above 0x7F and a surrogate pair;
- inside a sliced source.

It also splits a string over string separators. The runner checks the following:

1. A strict build of `InMiddle` compiles.
2. A strict build of `SplitStrings` stops past `MakeSeparatorList`, at `Ordinal.EqualsIgnoreCase_Scalar` [CoreLib 14333, IL 0x0E], lane A's `Unsafe.AddByteOffset` site.
3. A trapping build of `Probe.All` has no trap in `MakeSeparatorList` or `SpanHelpers.IndexOfChar`. In Edge, it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-665-span-substring-search
```

Results are written to `artifacts/stage-665-span-substring-search/results.json`.
