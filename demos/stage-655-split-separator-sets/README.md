# Stage 655 · Split over separator sets

`String.Split` over separator characters goes through CoreLib's `String.MakeSeparatorListAny`. In Wasm, `Vector128` is not accelerated, so it filters every character through a `ProbabilisticMap` bloom filter. The map's eight `uint` fields are addressed as one block through `Unsafe.Add`, which no managed location represents. Before this stage, that was a located -2 at `ProbabilisticMap::.ctor` [CoreLib 15178, IL 0x3B].

[Decision 0214](../../docs/decisions/0214-probabilistic-map-separators.md) removes the map and lowers its `Contains` to the exact character-span search.

This .NET 10 library splits strings over four or more separators:

- ASCII separators;
- separators with a non-zero high byte (U+2028, U+00E9, U+0141, U+20AC);
- leading, trailing and adjacent separators, with and without `RemoveEmptyEntries`;
- a count limit;
- text whose characters pass the filter's bit tests but aren't separators (`'A'` against U+0141, U+0101 against U+0100).

The runner checks the following:

1. A strict build of `AsciiSeparators` now stops past `MakeSeparatorListAny`, at `Ordinal.EqualsIgnoreCase_Scalar` [CoreLib 14333, IL 0x0E], lane A's `Unsafe.AddByteOffset` site.
2. Trapping builds of `Probe.Matching` and `Probe.All` have no trap in `MakeSeparatorListAny`, in `ProbabilisticMap::.ctor` or in `ProbabilisticMap::Contains`.
3. `Probe.All` folds the cases that find no separator, so every character runs the lowered search. It matches the x86 CLR in Edge without reaching a trap.

`Probe.Matching` holds the cases that find separators. It is compiled but not yet run. In Edge it reaches `ValueListBuilder<int>.Append`, which fails with a Wasm illegal cast independent of this lowering; lane G1 owns `ValueListBuilder<int>`. The oracle still records every case's x86 CLR value.

```sh
npm run demo -- stage-655-split-separator-sets
```

Results are written to `artifacts/stage-655-split-separator-sets/results.json`.
