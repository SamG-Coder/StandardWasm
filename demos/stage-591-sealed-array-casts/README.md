# Stage 591 · Casts to arrays of sealed classes

Run `npm run demo -- stage-591-sealed-array-casts` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Swarm G7 (#329). [Decision 0195](../../docs/decisions/0195-sealed-reference-array-casts.md) admits
`castclass T[]` and `isinst T[]` when `T` is `string` or a sealed reference class. Array covariance
then admits only `T[]` itself, which is exactly the registered `T[]` vector. This is the shape of
System.Drawing's `SystemPens.FromSystemColor` (`cache as Pen[]`).

Cases (an ordinary C# library, compared with the x86 CLR):
- **SealedClassArrayTests:** `is Brush[]` over sealed-class, string, other-class, `object[]`, string,
  unsealed-class and `int[]` values.
- **StringArrayTests:** `is string[]` over the same values.
- **SealedArrayCast:** `castclass Brush[]` from `object`, then read the elements.
- **CacheOrCreate:** reuse or create a cached `Brush[]` in a static `object` field.
- **ClonedStringArray:** `(string[])names.Clone()`, the shape of `DateTimeFormatInfo.get_MonthNames`
  and `GetMergedPatterns`. `Array.Clone` now also accepts reference-element vectors.
- **FailedSealedArrayCast:** `(string[])` of an `object[]` raises `InvalidCastException`.
- **UnsealedArrayTests:** `is Shape[]` for an unsealed `Shape`. Expected: a located -2 at the cast
  (IL 0x0f), because a `Square[]` would also be a `Shape[]`.

On main 9c072912 every case was -2. With this change the compiled cases match the x86 CLR in Edge.
