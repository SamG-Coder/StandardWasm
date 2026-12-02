# Stage 500 · Generic type definitions

Run `npm run demo -- stage-500-generic-type-definitions` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib's `Nullable.GetUnderlyingType(Type)` tests `IsGenericType` and then `IsGenericTypeDefinition`
before reading the definition and the arguments. The WinForms whole-program stop was that
`IsGenericTypeDefinition` call (#315). Runtime type descriptors already answer `IsGenericType`,
`GetGenericTypeDefinition` and `GetGenericArguments` from generated tables. `IsGenericTypeDefinition` joins
them as a predicate (record 478). It is true only for a TypeDef descriptor that owns generic parameters,
such as `typeof(List<>)`, and never for a closed instantiation or an array.

These descriptor operations also accept a receiver of the `Type` class, as decision 0110's descriptor reads
do, for example a `Type` read from a field. If the program allocates a `Type` subclass, the first such read
is reported as -2.

- **Definitions:** `List<>` and `Nullable<>` are definitions; `List<int>`, `string` and `int[]` are not.
- **Underlying:** `GetUnderlyingType` of `int?`, `int`, `Nullable<>`, `List<int>` and `DateTime?`.
- **ThroughVariable:** the same through a `Type` parameter and a static `Type` field.

All three results match the CLR.
