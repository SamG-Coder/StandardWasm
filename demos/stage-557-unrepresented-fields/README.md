# Stage 557 · Unrepresented fields

Run `npm run demo -- stage-557-unrepresented-fields` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

The WinForms trapping build (decision 0180, #232) reached `Exception.Message`'s formatting path in
CoreLib and stopped at two -1 (malformed) sites:
- `ProbabilisticWithAsciiCharSearchValues<T>::.ctor` at `stfld _map`, a field of a generic instance.
- `ProbabilisticMapState::.ctor` at `ldflda _slowContainsValuesPtr`, a field it declares itself.

Both fields exist, so the IL is valid. `_slowContainsValuesPtr` is a `ReadOnlySpan<char>*`, which no
StandardWasm layout represents, and `_map` embeds the struct that holds it. `ObjectLayouts.FieldOrdinal`
reports such a field as absent from the closed layout. `AssemblyBundle.ResolveField` (MemberRef
fields) and `LinkOperands` (FieldDef fields) now report it as a located -2 (unsupported) instead of
-1, so a trapping build traps the method.

A pointer to a generic instantiation (`ReadOnlySpan<char>*`) now has the null-only representation
that an opaque named pointee already had (`PointerSignatures.ReadStorage`). The instantiation's
definition must bind, its layout is not needed, and storing a non-null address stays diagnosed.
`ProbabilisticWithAsciiCharSearchValues<T>::.ctor` then compiles past `stfld _map`, so
`MemoryStream`, `UnmanagedMemoryStream` and `SearchValues` reach their next stops (`Unsafe` sites).

Cases, an ordinary net10.0 library:
- **Supported:** an ordinary struct and a generic class's `int` field match the x86 CLR in Edge.
- **GenericInstanceField:** reads `Box<int>.State.Value`, where `State` embeds a
  `ReadOnlySpan<char>*` field. It was -1, then a located -2; it now matches the CLR.
- **NullPointerField:** CoreLib's SearchValues constructor shape. A generic class stores a new
  `MapState` (scalar, `char[]` and null `ReadOnlySpan<char>*` fields) in a readonly field and reads it
  back. It matches the CLR.
- **SpanAddressDiagnostic:** stores `&values`, the address of a `ReadOnlySpan<char>` local, in that
  field. A located -2 at the `ldloca.s`.
