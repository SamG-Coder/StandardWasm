# Stage 683 · Enum hash codes and equality

Run `npm run demo -- stage-683-enum-hash-equality` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point
`STANDARDWASM_COMPILER_PATH` at it.

From G4's startup trap list on #232: generic CoreLib collections trapped for every enum instantiation, at
`Dictionary<TKey,TValue>.TryInsert` @75, `EnumEqualityComparer<T>.GetHashCode`, `ObjectEqualityComparer<T>.Equals`
@24 and `RuntimeHelpers.EnumEquals<T>`. Two operations caused it:
- **`constrained. TEnum callvirt Object::GetHashCode()`.** An enum never overrides it, so the CLR runs
  `Enum.GetHashCode`, which hashes the underlying integer exactly as that primitive does. For 4-byte and 8-byte enums
  the call now takes the primitive's receiver cell (`ConstrainedValueCalls`). int/uint and long/ulong hash their bits
  identically, so the signedness the storage doesn't record can't change the result.
- **`x.Equals((object)y)` on two values of one enum `T`** (`ldarga x; ldarg y; box T; constrained. T callvirt
  Object::Equals`). The CLR runs `Enum.Equals`, and the box always holds a `T`, so the result is the equality of
  the underlying values. The records become `ldarg x; ldarg y; nop; ceq` (`EnumBoxedEquals`).

`Equals` with any other argument, `ToString`, and narrow enums (byte, sbyte, short, ushort) keep their existing
diagnoses. The x86 CLR runs the same DLL as the oracle, and Edge must match its 6 results.

A full `Dictionary<TEnum, V>` reaches CoreLib code that is still diagnosed elsewhere: `Ordinal.EqualsIgnoreCase_Scalar`,
CoreLib 14333 IL 0x0E, which is other lanes' work. So this stage calls the operations directly and through
`EqualityComparer<T>.Default`.
