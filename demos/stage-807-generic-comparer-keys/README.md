# Stage 807: constrained calls on reference type parameters

CoreLib's generic comparers call `T`'s `Equals` and `GetHashCode` through `ldarga`, then `constrained. !0`, then
`callvirt Object::…`. That covers `ObjectEqualityComparer<T>` and `GenericEqualityComparer<T>` (#232 startup rows
459, 862, 1024). WinForms' `Dictionary<Type, …>` caches bind `T` to `System.Type`. This stage covers two changes:

- **Arguments above the receiver.** `ConstrainedReferenceCalls` handled only a dereference of the address on top of
  the stack, so it took zero-argument calls only. When the receiver address is a local's own (`ldarga`/`ldloca`),
  followed by at most one argument (possibly boxed), the address now becomes a load of the local and the call an
  ordinary callvirt. That covers `Equals(object)` as well as `GetHashCode` and `ToString`.
- **A `Type` receiver.** A `Type` is a descriptor (decision 0110). On a descriptor or a descriptor-holding `Type`
  layout, `Object`'s root slots are dispatched like an `Object` receiver's (decision 0163). The dispatcher's
  descriptor arm runs `RuntimeType`'s exact behavior (reference equality, the identity hash, the display name), and
  the overrides of any allocated `Type` subclass stay in place.

The cases make the same constrained calls on `Type`, on an ordinary class and on `object`. The x86 CLR is the
oracle in Edge:

```powershell
npm run demo -- stage-807-generic-comparer-keys --no-rebuild
```

`ObjectEqualityComparer<Type>` itself still stops. Its null test copies the descriptor-typed parameter into a local
of type `T`, which resolves to `Type`'s class layout, so the local and parameter representations differ
(decision 0110).
