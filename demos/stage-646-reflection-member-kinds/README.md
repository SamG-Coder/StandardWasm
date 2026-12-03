# Stage 646 · MemberType on Type descriptors

Run `npm run demo -- stage-646-reflection-member-kinds` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is lane C2's follow-up to #599 on #329. The WinForms reference app's trapping build had one dispatcher trap left, at `Type.FilterNameImpl` IL 44: `callvirt MemberInfo::get_MemberType` on a `MemberInfo` parameter that holds a Type descriptor. A descriptor isn't a `RuntimeType`, so the upstream override can't run on it (decision 0188).

## MemberType as a descriptor operation

`MemberInfo.get_MemberType` (or `Type.get_MemberType`) on a descriptor receiver lowers to record kind 763, `RuntimeTypeMemberType`, which calls a link-time table over the program's reached descriptors. This follows decision 0188 and uses the same helper machinery as `Type.GetTypeCode`.

**The answers come from `RuntimeType.MemberType`:** `TypeInfo` (32) when `IsPublic` or `IsNotPublic` holds, and `NestedType` (128) otherwise.
- **Nominal types:** the TypeDef's visibility bits. `NotPublic` and `Public` give `TypeInfo`, and the six nested visibilities give `NestedType`.
- **Closed generics:** their definition's flags, so `List<int>.Enumerator` is `NestedType`.
- **Arrays:** always `TypeInfo`. The CLR gives every array `Public` visibility, even an array of a nested private struct, and the oracle checks that.
- **Anything else:** a descriptor with no entry (a synthesized row) reaches the helper's `unreachable` instead of getting a default answer.

**Null receivers:** `callvirt`'s null check runs first and throws the typed `NullReferenceException`.

**The 0110 guard:** as for the other 0188 members, the first read from a widened `MemberInfo` value is recorded. If the program allocates a real `Type` or `MemberInfo` subclass, that read is reported as a located -2.

## Descriptors passed to MemberInfo parameters

`FilterNameImpl` receives the descriptor as a `MemberInfo` parameter. On main, a call that passes `typeof(T)` to a `MemberInfo` or `Type` class parameter stopped with -2 at the call: `StackDepths.DescriptorAsClass` (#401) rejected it before decision 0110's widening retry could verify it. That retry runs only after a -1.

`DescriptorAsClass` now excludes classes that hold that descriptor kind under 0110 (`System.Type` and `MemberInfo` for a Type descriptor, `Module` for a Module descriptor). The call is a -1, and the retry verifies it with the descriptor assignable to the class, as a store to a `MemberInfo[]` element already was. A descriptor passed to `RuntimeType` or another class with fields of its own is still a located -2.

## Kernels

| Kernel | What it covers | x86 CLR = Edge |
| --- | --- | ---: |
| `TopLevelType` | `MemberInfo member = typeof(Outer)` | 32 |
| `NestedType` | a public nested class | 128 |
| `WidenedKinds` | nine descriptors stored in a `MemberInfo[]` (Object, a class, a nested class, a nested private struct, an enum, Int32, `List<int>`, `List<int>.Enumerator`, `Dictionary<int, string>.KeyCollection`); one bit per `NestedType` | 99 |
| `ArrayKinds` | `int[]`, `Outer.Inner[]`, an array of a nested private struct, `string[]`; two bits each, 1 for `TypeInfo` | 85 |
| `MemberParameter` | `FilterNameImpl`'s shape: `Name` and `MemberType` read from a `MemberInfo` parameter | 15 |
| `NullMember` | a null `MemberInfo` receiver: the CLR throws `NullReferenceException` (-7) | -7 |

Main 815922ab stops every kernel with -2 (strict native compiles): at the `get_MemberType` call, or at the call that passes a descriptor to a `MemberInfo` parameter (`MemberParameter` IL 0x0F).

**Not covered:** `Type.FilterName` itself is a `MemberFilter` delegate whose `Invoke` takes the descriptor argument, which is still -2 (delegate work). `String.Substring` and `String.StartsWith` reach an unrelated `SearchValues`/raw-string stop, so the fixture compares characters directly.

Results are written to `artifacts/stage-646-reflection-member-kinds/`.
