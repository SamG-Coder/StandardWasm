# 0188 · Reflection virtual members on runtime descriptors

Status: proposed in #329 by Claude (swarm G4). The first member, `GetEnumUnderlyingType`, is implemented in Stage 577 (record kind 760, `RuntimeEnumUnderlyingTypes`). Its non-enum path calls CoreLib's own `RuntimeType.ThrowMustBeEnum`, so the exception is the CLR's own, not synthesized. The second member, `IsAssignableFrom` with a non-literal receiver, is implemented in Stage 579 (record kind 761). It uses a two-bit relation table over the reached nominal reference descriptors, with the same relation as Stage 231. `IsSubclassOf` (record kind 762) uses the same table shape with a strict base-class relation, and a null argument calls CoreLib's own `ArgumentNullException.Throw("type")`. Builds on decisions 0053, 0059 and 0110, and on #315's descriptor predicates (`IsGenericTypeDefinition`, `GetTypeCode`). Lane B owns 0110 and is asked to review.

## Problem

In the WinForms reference census, `typeof(T)`, `GetType()` and `Assembly` values are runtime descriptors (decisions 0053 and 0059), not upstream `RuntimeType` or `RuntimeAssembly` objects. A `callvirt` of a `Type`, `MemberInfo` or `Assembly` virtual whose receiver is a descriptor can't run the upstream override. That body reads `RuntimeTypeHandle`, `m_handle` and QCalls, which a descriptor doesn't have. `StackDepths` reports such a call as -2: "an unlowered reflection member is valid IL, but a compiler descriptor cannot be sent to an upstream body".

The G4 probe measured this on main `a3e5464b` as the largest group of dispatch blockers.

| Cause | Methods | Sites |
| --- | ---: | ---: |
| Upstream virtual with a descriptor receiver (StackDepths:162) | 145 | 47 |
| `MemberInfo.Name` on a non-Type `MemberInfo` (StackDepths:188) | 20 | 16 |
| Related untagged reflection -2s | ~26 | ~15 |

The members, by methods blocked:

| Member | Methods |
| --- | ---: |
| `Type.GetEnumUnderlyingType` (`Enum.TryFormatUnconstrained` alone) | 47 |
| `Assembly.Location` | 22 |
| `Assembly.GetManifestResourceStream` | 14 |
| `Type.IsAssignableFrom` | 13 |
| `Type.get_FullName` of a closed generic | 12 |
| `Type.GetProperties` | 7 |
| `Type.MakeGenericType`, `GetConstructors`, `IsSubclassOf`, `Assembly.GetName`, `get_FullName` | a few each |

General virtual dispatch isn't the answer here. A descriptor has no slot bodies, and an upstream override can't execute on one.

## Decision

1. **One descriptor operation per member.** A `Type`, `MemberInfo` or `Assembly` virtual whose verified receiver is a descriptor lowers to its own record kind (760 onwards, reserved for G4), never to the upstream body. `RuntimeTypeMetadata.CoreTypeDescriptorOperation` recognizes the member by CoreLib definition, name and exact signature, as it already does for `IsGenericType`, `IsEnum`, `IsValueType`, `IsGenericTypeDefinition` and `GetTypeCode`.
2. **A link-time table.** Each operation is a synthesized function over the program's reached descriptor globals, written after discovery, like `RuntimeTypePredicates.Write`. It compares the receiver with each descriptor by `ref.eq` and returns the answer fixed at link time. The CLR determines these answers from metadata alone, for example an enum's underlying type. They are exact for every descriptor the program can hold.
3. **Null and unknown receivers.**
   - A null receiver raises the typed `NullReferenceException` before the helper, as for any `callvirt`.
   - If the table has no entry for a descriptor (synthesized rows, the shapes `RuntimeTypeCodes` documents), the helper traps with `unreachable`. It never answers a default.
   - An operation the linker can't build for some reached descriptor is reported as a located -2 at its first call site.
4. **CLR exceptions.** If the CLR throws for a descriptor, the helper throws the same exception type with CoreLib's message. Example: `Type.GetEnumUnderlyingType()` on a non-enum throws `ArgumentException` ("Type provided must be an Enum.", parameter `enumType`). The exceptions use decision 0013's typed allocation.
5. **Decision 0110's guard still applies.** These operations are exact only while every `Type`-class value is a descriptor or null. As with the name reads, the linker records the first such call site (`RuntimeReflectionPlan.TypeClassRead`). If the program allocates a `Type`, `MemberInfo` or `Assembly` subclass (`VirtualDispatch.AllocatesTypeSubclass` or `AllocatesAssemblySubclass`), it reports that site as -2.
6. **No change elsewhere.** Members without an operation keep today's located -2, which names the member. Nothing else changes in dispatch: a real `Type` subclass allocated by the program still dispatches through `VirtualDispatch` over its slot bodies.

## First members

Each member is its own PR with its own stage (576 onwards), compared with the x86 CLR in Edge.

1. **`Type.GetEnumUnderlyingType()`.**
   - An enum descriptor answers the descriptor of its underlying primitive. The linker registers that descriptor global if the program hasn't reached it yet, so `typeof(int)` identity holds: `ReferenceEquals(e.GetType().GetEnumUnderlyingType(), typeof(int))` is true.
   - A non-enum descriptor throws `ArgumentException`.
   - This reuses `RuntimeTypeCodes`' enum handling. An enum over `char` or `bool` answers `Char` or `Boolean`. An enum nested in a generic type has no entry, so it traps, per point 3.
2. **`Type.IsAssignableFrom(Type)`, `IsSubclassOf(Type)` and `IsInstanceOfType(object)`.** These become a pairwise table over reached descriptors, using the compiler's own assignability (`SignatureTypes.Assignable`, interfaces included). `RuntimeTypeRelations` already lowers `IsAssignableTo` and `IsAssignableFrom` when it can prove the receiver's factory. The table covers every other descriptor pair.
3. **`Assembly.Location` and `Assembly.GetManifestResourceStream`** need a platform answer, so each gets its own decision before it's implemented.
   - **`Location`:** proposed `""`, which is what the CLR returns for an assembly loaded from bytes or bundled in a single-file app. Then `AppContext.GetBaseDirectoryCore` falls back to `APP_CONTEXT_BASE_DIRECTORY`, which the launch host supplies.
   - **`GetManifestResourceStream`:** reads the dropped image's manifest resources, which the bundle already holds.

## Semantics and limits

- Descriptor identity is unchanged (decision 0053), so answers keep `typeof` identity.
- A closed generic's `FullName` stays -2 under decision 0110 until assembly-qualified argument text is implemented. That's a separate member.
- `MemberInfo.Name` on `MethodInfo`, `PropertyInfo` or `FieldInfo` (StackDepths:188) needs member descriptors, which don't exist (decision 0059 covers types, modules and assemblies). It stays -2, and is out of scope for this decision.

## Amendment: MemberType (lane C2, #329, Stage 646)

`MemberInfo.MemberType`, called through `MemberInfo::get_MemberType` or `Type::get_MemberType`, is the next member. It has record kind 763, taken from G4's 760–779 block for this 0188 member.
- **Answer:** the link-time table returns what `RuntimeType.MemberType` returns. That is `TypeInfo` (32) when the TypeDef's visibility is `NotPublic` or `Public`, and `NestedType` (128) for the nested visibilities.
- **Closed generics and arrays:** a closed generic uses its definition's flags. An array is always `TypeInfo`, because the CLR gives arrays `Public` visibility; Stage 646's oracle checks this.
- **Other descriptors:** a descriptor with no entry traps, per point 3.

The WinForms site, `Type.FilterNameImpl`, receives the descriptor as a `MemberInfo` parameter. So decision 0110's widening retry now also covers a descriptor argument passed to a class that holds that descriptor kind. `StackDepths.DescriptorAsClass` no longer rejects such a call as -2 before the retry. A descriptor passed to `RuntimeType`, or to another class with stored fields, stays -2.

## Verification

Each member's stage is an ordinary net10.0 library run as the x86 CLR oracle. Edge must return the same values for:
- enums of every underlying width, including `char`- and `bool`-backed enums if C# can express them through IL
- non-enum types (the exception message and parameter name)
- `ReferenceEquals` identity with `typeof`
- a null receiver

The census delta for each member is recorded in its PR.
