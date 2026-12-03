# 0214 · Remove the separator ProbabilisticMap in String.Split

## Context

CoreLib's `String.MakeSeparatorListAny(ReadOnlySpan<char>, ReadOnlySpan<char>, ref ValueListBuilder<int>)` handles every `String.Split` and `MemoryExtensions.Split` over separator characters. When `Vector128` is not hardware accelerated (as in Wasm), or for more than three separators, it filters each character through a `System.Buffers.ProbabilisticMap` local:

```
ldloca map; ldarg separators; call ProbabilisticMap::.ctor(ReadOnlySpan<char>)
ldloca map; call Unsafe.As<ProbabilisticMap, uint>; stloc charMap
...
ldloc charMap; ldarg separators; <ch>; call ProbabilisticMap::Contains(ref uint, ReadOnlySpan<char>, int)
```

The map is eight `uint` fields, `_e0` to `_e7`. The constructor and `IsCharBitSet` treat them as one 32-byte block, reached through `Unsafe.Add` over `ref _e0`. A managed field location can't represent that. #605 made the constructor's `ldflda _e0` a located -2 at [CoreLib 15178, IL 0x3B], and that was the WinForms build stop for FrameworkName and Split (#232, lane G1b).

## Decision

`ProbabilisticMapCalls` (a `CoreLibCallLowering` rule with its own phase, before the `Unsafe` rewrites) removes the map when both of its locals have exactly the uses shown above:

- The constructor's separators argument is evaluated and dropped.
- The `Unsafe.As` cast and its store disappear.
- Each `Contains` becomes the character-span `Contains` search (`FindCharacterInSpan`) over `(separators, ch)`.

The rule requires all of the following:

- the methods are CoreLib's own `System.Buffers.ProbabilisticMap::.ctor` and `static bool Contains(ref uint, ReadOnlySpan<char>, int)`;
- no branch enters the call's arguments;
- the needle is a zero-extended `ldind.u2`.

Any other use of either local leaves the IL to the ordinary lowering and its diagnostic.

## Why it's exact

`Contains(ref charMap, values, ch)` returns:

```
IsCharBitSet(charMap, (byte)ch) && IsCharBitSet(charMap, (byte)(ch >> 8)) && values.Contains((char)ch)
```

For each value, the constructor sets the bit of its low byte and the bit of its high byte. When the high byte is zero, it sets bit 0 instead.

- A character in `values` always passes both bit tests.
- Every result is confirmed by the exact search.

So the result is `values.Contains((char)ch)`, and the needle is already in `char` range. The constructor writes only the local, reads `values` without side effects, and throws nothing. Removing it changes no observable state.

## Verification

[Stage 655](../../demos/stage-655-split-separator-sets/README.md) splits strings over four or more separator characters and checks these things:

- Strict builds now stop past `MakeSeparatorListAny`.
- A trapping build has no trap in `MakeSeparatorListAny` or in `ProbabilisticMap`.
- The cases that find no separator, including the filter's false positives, match the x86 CLR in Edge. They run the lowered search on every character.

Cases that find separators reach `ValueListBuilder<int>.Append`. Its Wasm illegal cast is independent of this rule and belongs to lane G1.
