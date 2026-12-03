# Stage 579 · Type.IsAssignableFrom and IsSubclassOf on runtime descriptors

Run `npm run demo -- stage-579-descriptor-assignability` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first by compiling `BootstrapLibrary.dll` natively, then set `STANDARDWASM_COMPILER_PATH`.

This is the second member of decision 0188 (#329, swarm G4). Stage 231 answers `typeof(X).IsAssignableFrom(t)`, whose receiver is a literal. WinForms, TypeConverter and System.Text.Json call `IsAssignableFrom` on receivers known only at run time (`componentType.IsAssignableFrom(type)`). A descriptor can't run the upstream `RuntimeType` override, so `StackDepths` reported those calls as -2.

## Change

- **Staging.** `IsAssignableFrom` on a descriptor receiver, with a `Type` or null argument, lowers to record kind 761, `RuntimeTypeAssignableFrom`. `StageVirtualCall` now also classifies two-operand descriptor members. A real `Type` subclass receiver keeps virtual dispatch (#544).
- **The table.** The helper, `RuntimeTypeRelations.WriteAssignableFrom`, uses a link-time relation table over the reached nominal reference descriptors:
  - **Rows (receivers):** descriptors without generic arguments, since a closed generic target may need interface variance, as in Stage 231.
  - **Columns (sources):** every nominal reference descriptor, including closed generics.
  - **Relation:** the same as Stage 231's: identity, `Object`, linked bases and InterfaceImpl edges.
- **Storage.** Two bits per pair (*established*, *assignable*) live in the passive data segment and are read through a cached `char[]`. Code size and lookup time are linear in the number of descriptors.
- **Layouts.** Once every body is compiled, the linker registers a layout for each reached descriptor (`RegisterDescriptorLayouts`), so types named only by `typeof` appear in the table.

## Semantics

| Case | Result |
| --- | --- |
| `IsAssignableFrom(null)` | `false`, as in the CLR |
| Null receiver | `NullReferenceException` at the call site |
| Receiver or argument outside the table: value types, arrays, generic definitions, closed generic receivers, a real `Type` subclass instance | `unreachable` (unestablished); it never guesses |
| A negative answer that would need an interface map that isn't loaded | `unreachable` (unestablished) |

## Fixture

An ordinary net10.0 library whose receivers are parameters, static fields and `GetType()` results. The x86 CLR runs it as the oracle. Edge must return the same 8 values, and the compiler must report the `Reject*` kernel as a located -2.

| Kernel | Shape |
| --- | --- |
| `ClassBases` | base, derived, sealed and unrelated classes, and `object` as a source |
| `Interfaces` | implemented, inherited (`IPolygon : IShape`) and unrelated interfaces |
| `ObjectTarget` | `object` as the receiver, with class and interface sources |
| `ClosedGenericSource` | `Box<int>`, `Box<string>` and `Box<Unrelated>` deriving from `Shape` |
| `NullSource` | a null argument |
| `FieldsAndGetType` | receivers and sources from static fields and `GetType()` |
| `RejectStockTypeComparison` | WinForms' `Form.FindClosestStockType`: a `Type[]` element is returned where the caller compares results with `Type.op_Equality`. That demands a descriptor return, which decision 0110 never narrows from a `Type`-class value (#560). It must be -2, not -1. |

## Decision 0110 retry verdict

Previously such a body failed the strict pass with -1. The widening retry then got further and stopped at the refused return demand with a located -2, but the final "neither retry verifies" branch still reported the strict pass's -1. A -1 stops a trapping build. `MethodCompiler` now reports -2 whenever a widened retry ended at a located -2: the body is valid IL that needs an unsupported conversion, as decision 0110 already says for its other probe case. Issue #560 tracks the representation for lane B.

## IsSubclassOf

`Type.IsSubclassOf` on a descriptor receiver lowers to record kind 762, `RuntimeTypeSubclassOf`. It uses the same table shape with `RuntimeType.IsSubclassOf`'s relation:
- a strict walk of the receiver's base classes;
- `Object` counts for every receiver except `Object` itself, interfaces included, as CoreLib's own comment notes;
- a closed generic receiver follows its exact bases, so it's a row here too.

A null argument calls CoreLib's own `ArgumentNullException.Throw("type")`, as `ArgumentNullException.ThrowIfNull(type)` does. Kernels:
- `SubclassChains`: 10 pairs.
- `SubclassNull`: `ParamName == "type"`.
