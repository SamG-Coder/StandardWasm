# Stage 813 · Boxed enum conversions

Run `npm run demo -- stage-813-boxed-enum-conversions` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for the #232 startup row `AppContextConfigHelper.GetInt16Config @0x80`, the `IConvertible` dispatch. `Convert.ToInt32(object)`, `Convert.GetTypeCode(object)` and similar calls reach a value through `IConvertible`. WinForms converts enums this way in its type converters and AppContext switch reads. An enum box at an interface site was a located trap (lane C2's enum guard), because no enum body was bound.

`System.Enum` implements `ToBoolean`, `ToChar`, `ToSByte` through `ToUInt64`, `ToSingle`, `ToDouble` and `ToDecimal` as `Convert.ToX(GetValue())`, where `GetValue()` is the boxed underlying value. Its `GetTypeCode` returns the underlying type's code. Each of these gives exactly the underlying primitive's result, overflow included. So at those `IConvertible` sites an enum box takes its underlying primitive's box arm: the arm tests the tag's underlying element (`BoxedEnums`: `tag & 31`) instead of the exact primitive tag, and passes the same payload. `ToString`, `ToType` and `ToDateTime` produce enum names, conversion targets and exception text that differ from the primitive's, so they keep the trap. Formatting is a separate stage.

The kernels call `Convert.ToX(object)`, which also reaches CoreLib methods this compiler does not support yet (String's `IConvertible` parsing). So the runner compiles each kernel as a trapping build (decision 0180), where an unsupported method traps only if it runs, and every kernel must still return the CLR's value.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) with enums over `int`, `byte`, `long`, `sbyte` and `uint`, plus a `[Flags]` enum over `short`. Each kernel must return the x86 CLR's value in Edge.

| Kernel | Checks |
| --- | --- |
| `Int32FromEnums` | `Convert.ToInt32` of int, byte and sbyte enums (sign extension included) |
| `Int64FromWide` | `Convert.ToInt64` of long and uint enums |
| `FlagsCombination` | a combined `[Flags]` value and `None` |
| `OverflowChecked` | `OverflowException` from `ToByte`, `ToInt32` and `ToUInt16` out of range |
| `TypeCodes` | `Convert.GetTypeCode` gives the underlying type's code |
| `OtherConversions` | `ToBoolean`, `ToDouble`, `ToChar` |
| `PrimitivesAndStringsUnchanged` | int and short boxes at the same sites keep their own arms |

Before this stage, every enum kernel trapped at the `IConvertible` dispatch.
