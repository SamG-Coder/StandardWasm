# Stage 601 · Equatable receivers

Run `npm run demo -- stage-601-equatable-receivers` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib's `GenericEqualityComparer<T>.Equals` compares through the argument's address:

```
ldarga.s x; ldarg.2; constrained. !0; callvirt IEquatable<!0>::Equals(!0)
```

Every `Dictionary<TKey, TValue>` and `EqualityComparer<T>.Default` with an `IEquatable<T>` key reaches it.
These `ldarga.s` sites are in the #329 census (swarm G1). Before this stage, the compiler handled
them like this:

- **`int` and `uint`:** a located -2. The scalar resolver only knew `IComparable<T>.CompareTo`, which
  Stage 288 added.
- **`string`:** a **malformed** -1. `ConstrainedReferenceCalls` correctly turns the address into a
  load of the string. The interface call then reached the stack verifier with a `System.String`
  receiver, which is not a class layout, so the verifier read it as invalid IL. A -1 also aborts a
  decision 0180 trapping build, so this stopped trapping builds of CoreLib's ordinal string searches
  (Stage 600's `CompareInfo` entries).

Now:

- **`int` and `uint`:** `IEquatable<T>.Equals(T)` binds to the primitive's own `Equals` on the
  argument's address, as `CompareTo(T)` already did (ECMA-335 III.2.1). It proves the same closed
  `InterfaceImpl` and direct body, and checks a `bool` return in place of `int`.
- **`string`:** the call is valid IL, but StandardWasm has no interface dispatch on `System.String`.
  So it is a located unsupported -2 at the `constrained.` prefix, and a trapping build traps that
  method.

The fixture is an ordinary net10.0 library with generic helpers
`Same<T>(T, T) where T : IEquatable<T>` and `Order<T>(T, T) where T : IComparable<T>`:

- **IntSame, UIntSame:** equal, unequal, `int.MinValue` and `uint.MaxValue` arguments.
- **IntOrder:** `CompareTo` through the same path (Stage 288's shape) for `int` and `uint`.
- **PairSame:** a user struct's own `Equals(Pair)`.
- **StringDirect:** the non-generic `string.Equals` still compiles.
- **StringSame, StringOrder:** `T = string` is rejected with -2, located at the helper's
  `constrained.` prefix (IL_001D and IL_0003). The oracle reads those offsets from the helpers' IL.

The supported results match the x86 CLR in Edge.
