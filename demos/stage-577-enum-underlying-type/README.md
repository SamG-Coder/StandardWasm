# Stage 577 · Type.GetEnumUnderlyingType on runtime descriptors

Run `npm run demo -- stage-577-enum-underlying-type` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first by compiling `BootstrapLibrary.dll` natively, then set `STANDARDWASM_COMPILER_PATH`.

This is the first member of decision 0188, reflection virtual members on runtime descriptors (#329, swarm G4). It's the WinForms census's largest dispatch blocker: `Enum.TryFormatUnconstrained<TEnum>` runs `typeof(TEnum).GetEnumUnderlyingType()`, which blocked 47 reached methods. The upstream override, `RuntimeType.GetEnumUnderlyingType`, reads the runtime type handle. A descriptor doesn't have one, so `StackDepths` reported the call as -2.

## Change

`GetEnumUnderlyingType` on a descriptor receiver lowers to record kind 760, `RuntimeTypeEnumUnderlying`. Its helper, `RuntimeEnumUnderlyingTypes`, is a link-time `ref.eq` table over the reached descriptor globals:

| Descriptor | Result |
| --- | --- |
| Enum | The canonical descriptor of its underlying primitive, so `typeof(int)` identity holds. `RuntimeTypeCodes` reads the primitive from the enum's `value__` field, and `RuntimeTypeTokens.BindIdentity` adds its global if the program hadn't reached it yet. |
| Any other descriptor (primitives and `System.Enum` included) | Calls CoreLib's own `RuntimeType.ThrowMustBeEnum()`, compiled from IL, which throws `ArgumentException(SR.Arg_MustBeEnum, "enumType")` exactly as the CLR does. |
| Enum whose underlying type the linker can't establish (nested in a generic type, over `char` or `bool`, a synthesized row) | `unreachable`. It never guesses. |
| Null receiver | `NullReferenceException`, raised at the call site before the helper. |

A receiver that may be a real `Type` subclass keeps virtual dispatch, under decision 0110's guards.

## Fixture

An ordinary net10.0 library. The x86 CLR runs it as the oracle, and Edge must return the same 5 values.

| Kernel | Shape |
| --- | --- |
| `EveryWidth` | enums over `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long` and `ulong`, each answer reported by its `TypeCode` |
| `TypeofIdentity` | `ReferenceEquals` with `typeof(int)` and `typeof(ulong)`, the CoreLib enum `DayOfWeek`, and `==`/`!=` |
| `NonEnumThrows` | `int`, `string`, `System.Enum` and a class each throw exactly `ArgumentException` with `ParamName == "enumType"` |
| `UnderlyingOfUnderlying` | the answer is a primitive descriptor, so asking it again throws |
| `NullReceiver` | a null `Type` raises `NullReferenceException` |

## Census

Re-probed against the census bundle (main `a3e5464b` publish):
- **All 5 `GetEnumUnderlyingType` sites move past the call.** Two of the representative methods now compile fully.
- **`Enum.TryFormatUnconstrained` now stops at IL 0x45:** the generic `TryFormatPrimitiveDefault<int, uint>` call with span arguments (-1). The `op_Equality(underlying, typeof(int))` before it compiles.

## Limits

- **Reading the exception's `Message`** in an ordinary library stops in CoreLib's message formatting (a separate site). The fixture checks the exception type and `ParamName`.
- **`typeof(TEnum)` inside a generic method** of an ordinary library stops earlier, at `ldtoken !!0` (a generic-method site, G5).
