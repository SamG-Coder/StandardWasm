# Stage 578 · Constrained IEquatable<T>.Equals

Run `npm run demo -- stage-578-constrained-equatable` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first by compiling `BootstrapLibrary.dll` natively, then set `STANDARDWASM_COMPILER_PATH`.

CoreLib's `GenericEqualityComparer<T>.Equals` is the next stop on `Exception.Message` in a trapping WinForms build (#329, reported by lane G):

```
ldarga.s 1
ldarg.2
constrained. !T
callvirt IEquatable<T>::Equals
```

The fixture has the same IL in an ordinary generic class, closed over different argument types.

| `T` | What happens |
| --- | --- |
| `int`, `uint` | Previously -2. `PrimitiveReceivers.ResolveConstrainedScalar32Compare` handled only `IComparable<T>.CompareTo`; it now also accepts `IEquatable<T>.Equals(T) -> bool`. It uses the same InterfaceImpl proof and selects `Int32.Equals(int)` / `UInt32.Equals(uint)`, which runs on the live 32-bit cell. |
| `char` | Still a located -2, because only 32-bit scalars share that receiver ABI. |
| A user struct | `ConstrainedValueCalls` keeps the argument's location and calls the implementation directly. |
| Reference classes, including one whose `Equals(T)` is virtual and overridden | `ConstrainedReferenceCalls` dereferences the argument and makes an ordinary interface call. |
| `string` (CoreLib's case on that path) | `ConstrainedReferenceCalls` also produces an interface call on the `String` receiver. But `String` is a dedicated representation, not a class layout with InterfaceImpl rows, and interface dispatch has no `String` arm. The verifier reported this valid IL as malformed (-1). |

## Change

- `PrimitiveReceivers` accepts `IEquatable<T>.Equals` for `int`/`uint`, as described above.
- `StackDepths.CallShape` now reports a `String` passed where an interface is expected as unsupported: a located -2, never -1 and never a silent approximation. This follows the existing `ArrayAsReference` rule (#401). Supporting it needs a `String` arm in interface dispatch and `String` values in interface-typed slots, which is follow-up work for G4.

## Fixture

An ordinary net10.0 library. The x86 CLR runs it as the oracle. Edge must return its values for the value kernels, and the compiler must report both `Reject*` kernels as -2.

| Kernel | Shape |
| --- | --- |
| `RejectStrings` | `T = string` must be diagnosed (-2) |
| `Integers` | `T = int` and `T = uint` |
| `RejectCharacters` | `T = char` must be diagnosed (-2) |
| `Structs` | a user struct implementing `IEquatable<Point>` |
| `Classes` | a sealed user class, with null on either side |
| `VirtualEquals` | a base class whose virtual `Equals(Shape)` is overridden; the comparer must select the override |
