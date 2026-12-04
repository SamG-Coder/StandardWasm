# Stage 872 · 16-bit out conversions

`T.CreateTruncating(uint)` for a 16-bit `T` (char, short, ushort) reaches `UInt32.TryConvertToTruncating<T>(uint, out T)`, whose fallback is `result = default`: `initobj !!0` through a `ref T` (#232, first JIT #1633, @0x1cd). A closed `initobj` of a 16-bit `T` had no lowering.

**16-bit `initobj`.** Like Stage 812's byte case, a closed 16-bit `initobj` now stores zero through the packed 16-bit location, as `stind.i2` does. It writes to the managed character cell, or to linear memory for a native view.

`Probe.All` truncates `uint`, `int` and `long` values to `char` and `short` through generic math. It also runs an ordinary library's generic `out T` for T = char and short, written with `stobj` and cleared with `initobj`. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

```sh
npm run demo -- stage-872-sixteen-bit-out-conversions
```
