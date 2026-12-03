# Stage 641 · String.Insert and Remove

Run `npm run demo -- stage-641-string-insert` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib's `String.Insert` allocates its result with `FastAllocateString` and copies three ranges into
it with `Buffer.Memmove<char>(ref result._firstChar + k, ref source._firstChar + j, n)`.
`FreshStringMoves` (Stage 431) follows the fresh string through that code and rewrites the copies to
`array.copy`. Stage 431 had no runtime case for it, and a later change broke it unnoticed: `UnsafeCalls`
runs first and now lowers `Unsafe.Add<char>` to the bounds-checked `OffsetCharacterLocation` (decision
0145). `FreshStringMoves` recognized only the original call, so it stopped following the fresh string
and `ldflda String._firstChar` at IL_003e stayed a located -2. That is where the WinForms entry stopped
statically (#329, lane G's list on #232).

`FreshStringMoves` now also accepts the lowered element offset, which has the same stack effect
(`[location, int] -> [location]`) and keeps its bounds check.

The fixture is an ordinary net10.0 library. Each case hashes the length and every character of the
result:

- **InsertMiddle, InsertAtStart, InsertAtEnd:** all three copy ranges, two of which are empty at the
  ends.
- **InsertWide:** non-ASCII characters and a surrogate pair inserted between them.
- **InsertIntoEmpty, InsertEmpty:** the CLR returns `value` or `this` itself; the cases compare
  references.
- **InsertChained:** each insert's source is the previous fresh result.
- **RemoveMiddle, RemoveWide:** `String.Remove(int, int)` builds its result the same way with two
  copies; RemoveWide removes a surrogate pair.

`Probe.All` folds the nine values in order. The x86 CLR runs every case and `All`.

Whole-program compilation still stops later, inside the argument checks' exception path: `SR.Format`
passes SearchValues (Stage 557 gave its `ReadOnlySpan<char>*` field a null-only layout) and reaches
`Ordinal.EqualsIgnoreCase_Scalar` [CoreLib, MethodDef 14333, IL_000e], Stage 470's located -2 for
`Unsafe.AddByteOffset`. So the runner checks two things:

- **Strict builds** of `InsertMiddle` and `RemoveMiddle` stop at that site, past `String.Insert` and
  `String.Remove` (before this change, at [CoreLib, 2591, IL_003e]).
- **One trapping build** of `All` (decision 0180) turns that site and any other -2 into a located
  trap. The runner requires that no trap sits in `String.Insert` or `String.Remove`. Edge runs the
  module, which must reach no trap and return the CLR's value for `All`.

Each trapping build compiles most of CoreLib's reached code, so the runner builds `All` once instead
of each case, and Edge fetches the module from the evidence directory.

In Edge 158 the trapping build (2.9 MB, 119 traps) reaches no trap and `All` matches the x86 CLR
10.0.10, so all nine results agree. The runner takes about five minutes, most of it the trapping build.
