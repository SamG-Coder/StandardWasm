# Stage 787: comparer object bridges

The WinForms trap report listed five compiler -1 traps, status -1 meaning malformed IL, on methods with valid IL (#232).

- **`isinst !0` bound to `Nullable<T>`.** CoreLib's generic comparers test their object arguments with `isinst !0` in
  `EqualityComparer<T>`'s `IEqualityComparer.Equals` and `GetHashCode`, and in `Comparer<T>`'s `IComparer.Compare`.
  Virtual dispatch also instantiates them for `T = Nullable<U>`. `NullableBoxing.Argument` expected the token itself
  to spell `Nullable<U>`, so it read the type parameter's blob as malformed. It now takes `U` from the closed
  `Nullable` layout.
- **`isinst !0` and `castclass !0` bound to `object`.** These are the identity: the operand itself, with null staying
  null. Before, they fell through to the class cast.
- **A boxed struct stored as a generic interface over a generic instance.** `Dictionary<,>`'s
  `IEnumerable<KeyValuePair<,>>.GetEnumerator` boxes its `Enumerator` into an `IEnumerator<KeyValuePair<TKey, TValue>>`
  local. The interface-edge check only resolved `Vector128` as a generic-instance argument, so the store looked
  ill-typed. It now finds the closed `KeyValuePair` layout already registered.
- **`RuntimeType.GetMethodBase`.** It passes a value held as a `RuntimeType` class to `Type.op_Inequality`, whose
  parameter uses the Type descriptor representation (decision 0110). That's a representation mismatch on valid IL, so
  it is now a located -2 instead of a -1. No small library reaches it.

The library reproduces each shape in ordinary C#, with `o is T` in a generic class and a generic struct boxed as
`IHolder<KeyValuePair<K, V>>`. The x86 CLR is the oracle in Edge:

```powershell
npm run demo -- stage-787-comparer-object-bridges --no-rebuild
```
