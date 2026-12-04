# Stage 704 · Boolean and float receivers

Run `npm run demo -- stage-704-boolean-and-float-receivers` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for the #232 startup row `PropertyStore.AddOrRemoveValue @39`. `AddOrRemoveValue<T>(int key, T value, T defaultValue = default)` tests `value.Equals(defaultValue)`, which C# compiles to `ldarga.s value; ldarg defaultValue; box !!0; constrained. !!0 callvirt Object::Equals`. WinForms instantiates it with `bool` and `double` (and many enums and reference types, which already compiled).

The CLI `this` of a primitive is a managed address. Stages 250, 650 and 672 pass it as the existing managed cell for Int32, Int64 and native-word bodies, and Stage 671 does the same for `constrained.` calls. Boolean, Single and Double bodies read `this` only with `ldind.u1`, `ldind.r4` and `ldind.r8`, which `BooleanLocation`, `SingleLocation` and `DoubleLocation` (Stage 635) admit, so `PrimitiveReceivers` now maps those primitives to their cells too. The same mapping serves direct calls (`ldloca b; call Boolean::Equals(object)`) and constrained ones. Any other use of the receiver stays a located -2.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) with a `PropertyStore`-shaped `Store`. The fixture is compiled strictly, and each kernel must return the x86 CLR's value in Edge.

| Kernel | Checks |
| --- | --- |
| `StoreBooleans` | `AddOrRemoveValue<bool>` with default and explicit defaults |
| `StoreDoubles` | `AddOrRemoveValue<double>`: `-0.0` equals `0.0`, and `NaN.Equals(NaN)` is true (unlike `==`) |
| `StoreSingles` | `AddOrRemoveValue<float>` |
| `DirectEquals` | direct `Equals(object)` on bool, double and float locals, including a boxed double passed to `float.Equals` |
| `Hashes` | `GetHashCode` through `constrained.`, compared with direct calls, `-0.0` and `0.0` included |
| `RawHashes` | the hash bits of a double and a float |
| `Comparisons` | `IComparable<T>.CompareTo` on bool, double and float |
| `BooleanText` | `ToString` through `constrained.` on bool |

Before this stage, every kernel stopped at -2 on the receiver.

Not covered: `double.ToString()` stops inside CoreLib's number formatting, and a `char` parameter's address (`ldarga` of a char) is diagnosed before any receiver cell is chosen.
