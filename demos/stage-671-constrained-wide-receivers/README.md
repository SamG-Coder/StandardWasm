# Stage 671 · Constrained Int64 receivers

Run `npm run demo -- stage-671-constrained-wide-receivers` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-compiles milestone (#329, #232). It covers the `-2 opcode: constrained.` traps whose constrained type is `long` or `ulong`.

## The traps

CoreLib's generic collections reach primitive receivers through `constrained. !0 callvirt`:
- `Dictionary<TKey, TValue>.Remove` and `TryInsert` hash a value-type key with `GetHashCode`;
- `GenericEqualityComparer<T>.Equals` calls `IEquatable<T>.Equals`;
- `GenericComparer<T>.Compare` and `ArgumentOutOfRangeException.ThrowIfGreaterThan<T>` call `IComparable<T>.CompareTo`.

For `int` and `uint`, the call already passed the receiver address as the four-byte `Int32Location` cell to CoreLib's own override. Any other primitive stopped at -2. A probe of the WinForms trapping build showed `long` at `ThrowIfGreaterThan`'s `CompareTo`.

## The lowering

**The cell.** [Stage 650](../stage-650-direct-int64-receiver/README.md) (G1b) binds direct `call Int64::…` instructions to the existing `Int64Location` cell, because the Int64 and UInt64 bodies read `this` only with `ldind.i8`. The `constrained.` path now uses the same cell:
- `PrimitiveReceivers.ConstrainedCell` maps int32 and uint32 to `Int32Location`, and int64 and uint64 to `Int64Location`.
- `ResolveConstrainedScalarObjectSlot` and `ResolveConstrainedScalarCompare` select CoreLib's override as before.
- They then check the body with Stage 650's `DirectReceiver` for the 64-bit cell, so there's one receiver rule and no parallel path.

**The Object slots.** They now include `GetHashCode` beside `Equals(object)` and `ToString`. Int32 hashes were already folded to the value by `PrimitiveHashCalls`, and they still are. Int64's hash folds its high word, so it calls the real override.

**Unchanged:** other primitives (`nuint`, `char` and smaller widths) and structs keep their diagnostics.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`), compiled strictly. Each kernel must return the x86 CLR's value in Edge.

| Kernel | Calls |
| --- | --- |
| `Hash` | `constrained. long`/`ulong` `GetHashCode` |
| `EqualsBoxed` | `Equals(object)` with a long box, an int box with the same value, a ulong box and null |
| `CompareTo` | `IComparable<long>`/`<ulong>.CompareTo`, including `long.MinValue` and `ulong.MaxValue` |
| `Equatable` | `IEquatable<long>`/`<ulong>.Equals` |
| `DefaultComparer` | `EqualityComparer<long>.Default.Equals` (CoreLib's `GenericEqualityComparer<long>.Equals` IL_0013) and `GetHashCode` |

On the milestone head before this change, each kernel stops at -2 at its `constrained.`.
