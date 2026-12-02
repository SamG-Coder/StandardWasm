# Stage 430 · CoreLib vectors as sized layouts

Run `npm run demo -- stage-430-core-vector-layouts` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

CoreLib declares `Vector64<T>`, `Vector128<T>` and `Vector256<T>` with
`[StructLayout(Sequential, Size = 8, 16, 32)]`. The layout reader rejected every explicit `Size`,
so any type with a vector field, such as `IndexOfAnyAsciiSearcher.AsciiState`, was -2. That
stopped the unchanged WinForms app in `SearchValues.Create` (#232).

[Decision 0109](../../docs/decisions/0109-core-vector-sized-layouts.md) admits these layouts when
the declared size equals the proven natural size of their fields: one `ulong` for `Vector64`, two
`Vector64` halves for `Vector128`, and two `Vector128` halves for `Vector256`. They then lower as
ordinary nested value structs. This adds a sized layout, not SIMD support. Every vector operation
keeps decision 0105's lowering or its located diagnostic, and `IsHardwareAccelerated` folds as
before.

The base constructor `SearchValues<T>()` is `private protected`. A call to it through a generic
instantiation (a MemberRef on a TypeSpec) found no accessible candidate, so it failed with -6.
FamANDAssem now uses the family-access check when the member is in the caller's own assembly.

The fixture is an ordinary .NET 10 library. The x86 CLR runs it as the oracle, and Node and Edge
must return its value for every kernel:

- structs with `Vector256<byte>`, `Vector128<byte>` and `Vector64<ushort>` fields, nested,
  copied and defaulted
- vector fields of a class
- a `private protected` constructor of a generic base class

`RejectByteLaneArithmetic` and `RejectIntVectorFieldToSimd` must be diagnosed (-2).
