# Stage 882: Type descriptor locals

`Dictionary<Type, …>`, as in WinForms' type caches, makes `ObjectEqualityComparer<Type>` (#232 startup rows 459, 862 and
1024). Its `GetHashCode(T)` copies the argument into a `T` local (`ldarga 1; ldloca 0; initobj !0; …; ldobj !0; stloc.0`).
Its `Equals(T, T)` calls `constrained. !0 callvirt Object::Equals` on the first argument's address.

The virtual-call descriptor demand had given the comparer's `T` parameter the descriptor ABI. Its `T` local and `!0` cells
stayed `Type`-class typed, so `GetHashCode` merged a descriptor location with a class location at one branch target (-2).
Coordinator decision A on #232 (a decision 0110 amendment) applies here. A virtual slot declared over a generic parameter
keeps the descriptor-capable `Type` class. Descriptors then flow through the parameter, the `T` locals and the cells as
plain moves, under decision 0110's widening guards, and `Object`'s root slots dispatch through the descriptor arm. Stage
830's constrained-receiver lowering also accepts an address that linking has already made a frame cell.

The cases cover the comparer's `Equals` (including `null`) and `GetHashCode`, a `Dictionary<Type, int>` lookup and update,
plain `Type` locals compared with `==` and `ReferenceEquals`, and a generic `T` local bound to `Type`.

The strict parity harness runs every case in Edge. `ComparerHash` and `TypeLocal` match the x86 CLR. The other three
compile past the comparer bodies and stop at recorded sites:
- `Type.op_Equality`'s virtual `Type.Equals(Type)` for operands that are not `RuntimeType` (CoreLib 2891, IL 0x20). A real
  `Type` subclass would need it.
- `Dictionary`'s resource lookup at the NLS compare (CoreLib 13365, IL 0x01).

`Probe.All` then runs those three in one decision 0180 trapping build in Edge. It matches the CLR without reaching a trap:

```powershell
npm run demo -- stage-882-type-descriptor-locals --no-rebuild
```
