# Stage 655 · Split over separator sets

`String.Split` over separator characters goes through CoreLib's `String.MakeSeparatorListAny`. In Wasm, `Vector128` is not accelerated, so it filters every character through a `ProbabilisticMap` bloom filter. The map's eight `uint` fields are addressed as one block through `Unsafe.Add`, which no managed location represents. Before this stage, that was a located -2 at `ProbabilisticMap::.ctor` [CoreLib 15178, IL 0x3B].

[Decision 0216](../../docs/decisions/0216-probabilistic-map-separators.md) removes the map and lowers its `Contains` to the exact character-span search.

This .NET 10 library splits strings over four or more separators:

- ASCII separators;
- separators with a non-zero high byte (U+2028, U+00E9, U+0141, U+20AC);
- leading, trailing and adjacent separators, with and without `RemoveEmptyEntries`;
- a count limit;
- text whose characters pass the filter's bit tests but aren't separators (`'A'` against U+0141, U+0101 against U+0100).

The runner checks the following:

1. A strict build of `AsciiSeparators` now stops past `MakeSeparatorListAny`, at `Ordinal.EqualsIgnoreCase_Scalar` [CoreLib 14333, IL 0x0E], lane A's `Unsafe.AddByteOffset` site.
2. A trapping build of `Probe.All` has no trap in `MakeSeparatorListAny`, in `ProbabilisticMap::.ctor` or in `ProbabilisticMap::Contains`.
3. `Probe.All` folds every case and matches the x86 CLR in Edge without reaching a trap. The cases that find no separator run the lowered search on every character without appending to the separator list; the others also exercise `ValueListBuilder<int>.Append` over `SplitInternal`'s stackalloc span (lane G1, 14298d0f).

```sh
npm run demo -- stage-655-split-separator-sets
```

Results are written to `artifacts/stage-655-split-separator-sets/results.json`.
