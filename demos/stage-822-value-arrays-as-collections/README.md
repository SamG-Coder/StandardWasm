# Stage 822 · Struct and enum arrays as generic collections

Run `npm run demo -- stage-822-value-arrays-as-collections` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at
it.

On the 2172c31c trap list, `List<T>.AddRange`'s `ICollection<T>.get_Count` and `CopyTo` sites (dispatch traps 200 and
201, first JIT #1230 on the startup trace) trapped for some receivers. Stage 820's rule made a struct or enum array that
implements the interface a site trap, because SZArrayHelper was bound only for primitive, string and class elements.
Enum elements also hit a second gap: `ldelem T`/`stelem T` with an enum `T` was a located -2. That stopped
`List<TEnum>.Add` and its indexer on every compiler before this stage, and stopped `SZArrayHelper<TEnum>.get_Item`.

- **`SzArrayEnumeration.IsArrayInterface`** now admits struct and enum elements.
  - SZArrayHelper's members copy a struct element exactly as `ldelem` of that array does.
  - A struct or enum array is an exact array type (value arrays have no covariance), so direct calls bind as well.
- **`ldelem`/`stelem` with an enum token** is the underlying integer's `ldelem.*`/`stelem.*` (int/uint `i4`, long `i8`,
  narrow `i1`/`u1`/`i2`/`u2`). The enum array keeps its own Wasm heap, which `EnumArrayStorage` already gives the
  verifier and emitter for the opcode forms.

Node and Edge must return the x86 CLR's 12 results:

- for `Point[]`: `Count`, the indexer get and set (the set writes the array element), `AddRange`, `foreach` through
  `IEnumerable<T>`, `CopyTo` and `Array.AsReadOnly`;
- `List<Color>` add, indexer get and set, and `AddRange` from a `Color[]`;
- `Color[]` as `IList<Color>` and as `IEnumerable<Color>`;
- `List<T>` of a `byte` enum and of a `long` enum.

The same runner fails on the compiler before this change. Stages 252 and 284 pinned the struct array's `Count` as a
located -2; they now expect the CLR's value.

Not covered here: array covariance (a `Derived[]` as `IList<Base>`) stays as Stage 820 left it, a located -2 or site trap.
