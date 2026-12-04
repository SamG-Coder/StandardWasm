# Stage 903 · Generic trap names

Run `npm run demo -- stage-903-generic-trap-names` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329) and #232. Trap messages named a generic method by its definition only. A stop reported as `GenericEqualityComparer`1::Equals` was really `GenericEqualityComparer<nuint>`, which sent a lane down the wrong path for an hour. The same message is the census `report.html` row and the runtime trap text (looked up by the `"\0trapMethod"` ordinal), so all three now name the instantiation.

Before a compiled method's own trap is recorded, `MethodCompiler` gives `MissingAssemblyStubs` that method's closed declaring type and method arguments (`NameInstantiation`). The message then carries them after the type and after the method name:

- `'GenericTrapNames.Holder`1<System.UIntPtr>::Reference' (GenericTrapNames, MethodDef 0x06…)`
- `'GenericTrapNames.Kernels::Make<System.Int32>' (…)`

Arguments are CLR names: primitives as `System.UIntPtr` and so on, `System.String`, `System.Object`, enums and layouts by namespace and name (with their own arguments, nested), and arrays as `T[]`. The context is cleared right after that trap, so a later dispatch-site trap, which may come from another instantiation of the same definition, keeps naming the definition only.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`). Each kernel reaches a `TypedReference` (`__makeref`), which this compiler does not support, inside a generic method. Each trapping build must contain exactly one trap whose message names the instantiation, and in Edge the method must throw its trap's `InvalidProgramException` with that trap's `"\0trapMethod"` ordinal, where the x86 CLR returns a value.

| Kernel | Trap must name |
| --- | --- |
| `ClassMethod` | `GenericTrapNames.Holder`1<System.UIntPtr>::Reference` |
| `GenericMethod` | `GenericTrapNames.Kernels::Make<System.Int32>` |
| `NestedArguments` | `GenericTrapNames.Holder`1<System.Collections.Generic.List`1<System.String[]>>::Reference` |
