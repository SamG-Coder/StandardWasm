# Stage 672 · Constrained native-int receivers

Run `npm run demo -- stage-672-constrained-native-int-receivers` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-compiles milestone (#329, #232). It extends [Stage 671](../stage-671-constrained-wide-receivers/README.md) from `long`/`ulong` to `nint`/`nuint`.

## The trap

A probe of the WinForms trapping build logged `nuint` at `constrained. !0 callvirt Object::GetHashCode`. That is CoreLib's `Dictionary<nuint, …>` key hashing, and it stopped at -2: only int, uint, long and ulong had a receiver cell.

## The lowering

CoreLib's `IntPtr` and `UIntPtr` bodies read `this` only with `ldind.i`. For example, `UIntPtr.GetHashCode` is `ldarg.0; ldind.i; conv.i4; ret`, and `Equals(nuint)` and `CompareTo(nuint)` also use `ldind.i`. The `NativeIntLocation` cell admits that load.

Two changes:
- Stage 650's `PrimitiveReceivers.DirectReceiver` maps nint and nuint to `NativeIntLocation`.
- `ConstrainedCell` maps the same two types to that cell.

The `constrained.` path therefore passes the receiver address to CoreLib's own override, as int and uint already did with `Int32Location`. That includes `Equals(object)`, whose direct `call Equals(nuint)` on `this` uses the same cell.

Any other use of the receiver in a body stays a located -2 from the stack verifier.

**Known limit:** a direct `ldloca; call IntPtr::ToInt32` on a local stops at -2 before and after this change, because of how the local's address is typed. That's the direct-call side, which lane G1b owns.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`), compiled strictly. Each kernel must return the x86 CLR's value in Edge.

| Kernel | Calls |
| --- | --- |
| `Hash` | `constrained. nint`/`nuint` `GetHashCode` |
| `EqualsBoxed` | `Equals(object)` with an equal box, a `uint` box with the same bits, and null |
| `DefaultComparer` | `EqualityComparer<nint>`/`<nuint>.Default.Equals` (CoreLib's `GenericEqualityComparer<T>.Equals` IL_0013) |

On the milestone head before this change, each kernel stops at -2 at its `constrained.`.
