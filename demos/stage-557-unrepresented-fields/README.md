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

Cases, an ordinary net10.0 library:
- **Supported:** an ordinary struct and a generic class's `int` field match the x86 CLR in Edge.
- **GenericInstanceField:** reads `Box<int>.State.Value`, where `State` embeds a
  `ReadOnlySpan<char>*` field. It is a located -2 at the `State` access; on main it was -1.
