# Stage 670 · Constrained reference receivers

Run `npm run demo -- stage-670-constrained-reference-receivers` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-compiles milestone (#329, #232). It covers the `-2 opcode: constrained.` traps whose constrained type is a reference type.

## The traps

The native trapping build of the WinForms reference app traps at several `constrained. T callvirt M` instructions where `T` closes over a reference type. A temporary probe of `ConstrainedValueCalls.Resolve` (not committed) logged the closed types:
- `T = string` at `constrained. !0 callvirt Object::GetHashCode`, for example `ObjectEqualityComparer<T>.GetHashCode` IL_0025;
- a class at `constrained. !0 callvirt Object::ToString`;
- `Control` at WinForms' `OwnedObjectExtensions.IsOwnerHandleCreated` IL_002B, `constrained. !!1 callvirt Control::get_IsHandleCreated`.

`ConstrainedReferenceCalls.Lower` already folds the straight-line form `ldarga; args; constrained.` at its address load. These receivers take other routes:
- `IsOwnerHandleCreated` takes a `ref TOwner` parameter, so the address is `ldarg.1`.
- `ObjectEqualityComparer<T>.GetHashCode` loads `ldarga.s 1` at IL_0000 and keeps it on the stack across a null test and a branch.

Both fell through to the value-receiver path, which rejects a reference `T` with -2.

## The lowering

ECMA-335 III.2.1: when `T` is a reference type, the managed pointer is dereferenced and passed as `this` to an ordinary `callvirt`.

When `M` takes no arguments, the receiver address is the top of the stack, wherever it came from. `ConstrainedReferenceCalls.LowerDereference` splits the fused record into two:
- **`ldind.ref` at the prefix's offset:** a `LoadObjectIndirect` through the object cell vector, as an IL `ldind.ref` is linked.
- **The `callvirt` at the call's own offset:** the 6-byte prefix's record covered it, so no IL record uses it.

The call then links and dispatches like any `callvirt`. A null reference reaches it and throws `NullReferenceException`, as on the CLR.

**Unchanged:**
- calls with arguments, where the receiver lies under them;
- value types `T`, including the primitives beyond Int32/UInt32;
- non-TypeSpec tokens.

Those keep the value path's handling or its diagnostic.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`), compiled strictly. Each kernel must return the x86 CLR's value in Edge.

| Kernel | Shape | CLR |
| --- | --- | ---: |
| `ReadyThroughReference` | `ref T` with `T : Widget`, an abstract property override (`IsOwnerHandleCreated`'s shape) | 10 |
| `TextThroughReference` | `ref T` `ToString` on a class, a derived class through its base, and a string | 355 |
| `HashThroughReference` | `ref T` `GetHashCode` override | 28 |
| `NullThroughReference` | `ref T` holding null: `NullReferenceException` at the call | -7 |
| `ComparerHash` | `EqualityComparer<Named>.Default.GetHashCode`: CoreLib's `ObjectEqualityComparer<T>`, with the address kept across a branch | 14 |
| `ComparerHashOfNull` | the same comparer on null | 0 |

On the milestone head before this change, each kernel stops at -2 at its `constrained.`: IL_0001 in the `ref T` helpers, and IL_0025 in `ObjectEqualityComparer<T>.GetHashCode`.
