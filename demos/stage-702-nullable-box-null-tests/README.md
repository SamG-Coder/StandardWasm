# Stage 702 · Nullable box null tests

Run `npm run demo -- stage-702-nullable-box-null-tests` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for the #232 startup row `PropertyStore.TryGetValue @73`. WinForms' `PropertyStore.TryGetValue<T>(int key, out T value)` ends with `return value is not null`, which C# compiles to `box !!0; ldnull; cgt.un`. WinForms instantiates it with `T = Color?` and `T = FormCornerPreference?`, and boxing a `Nullable<T>` was diagnosed (decision 0087 left Nullable boxing to a separate lowering).

ECMA-335 III.4.1 boxes a `Nullable<T>` as null when it has no value and as a boxed `T` otherwise. A box that only meets a null test therefore observes exactly `hasValue`, so the compiler reads that field instead of allocating:

- `ldnull; cgt.un` (`is not null`) becomes `ldc.i4.0; cgt.un`, which is `hasValue`;
- `ldnull; ceq` (`is null`) becomes `ldc.i4.0; ceq`, which is `!hasValue`;
- `brtrue`/`brfalse` branch on `hasValue`.

Any other use of a `Nullable<T>` box is still diagnosed. The fold applies only when the closed layout's first field is CoreLib's `bool hasValue`.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) with a `PropertyStore`-shaped `Store` that keeps value types in `StrongBox<T>`. The fixture is compiled strictly, and each kernel must return the x86 CLR's value in Edge.

| Kernel | Checks |
| --- | --- |
| `StoredNullableStruct` | `TryGetValue<Shade?>` (a `Color`-shaped struct) for a value, a stored null and a missing key |
| `StoredNullableEnum` | `TryGetValue<Corner?>` for an enum value and a stored null |
| `CompareWithNull` | `value is null` (`ldnull; ceq`) on `int?` and a struct `?`, with and without a value |
| `BranchOnNull` | `value != null` (`brfalse`) on `long?` and an enum `?` |
| `ReadBeforeTest` | the nullable field read ahead of the test still throws `NullReferenceException` on a null holder |

Before this stage, every kernel stopped at -2 on the `box` of the `Nullable<T>`.
