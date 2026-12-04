# Stage 823 · IntPtr and UIntPtr equality on both receivers

Run `npm run demo -- stage-823-native-integer-equality` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at
it.

The Stage 852 paint probe stopped at `GenericEqualityComparer<nuint>.Equals` (IL 0x13), reached through
`Dictionary<TKey, TValue>.TryGetValue` from WinForms' `PropertyStore.GetValueOrDefault`. Its
`constrained. !0 call Equals(!0)` binds `UIntPtr.Equals(nuint)` with the native-word cell as `this`
(`NativeIntLocation`, Stage 672). The same method was already registered at the same key with the UIntPtr struct as
`this`: `UIntPtr.Equals(object)` calls `Equals(nuint)` on its own `this`, and that body is compiled for the boxed
UIntPtr arm (`VirtualDispatch.ExpandBoxes`), whose `this` is the nominal struct. The constrained call then found a
function whose receiver was not the cell, a located -2.

Both receivers are needed. The box arm's ABI passes the struct, and every other caller passes the cell, so the two
representations can't be merged without changing the boxed dispatch ABI. A direct call on `this` (an addressed receiver) made inside a body
compiled for the nominal struct now registers under that nominal context, as `ExpandBoxes` registers the box arm itself. The cell
variant stays at context 0. The same split applies to IntPtr and to the other primitives whose direct calls use a cell.

Node and Edge must return the x86 CLR's 8 results:

- `EqualityComparer<UIntPtr>.Default` and `EqualityComparer<IntPtr>.Default`;
- `Dictionary<UIntPtr, int>` and `Dictionary<IntPtr, int>` lookups, including a high-bit `nuint` key;
- direct `Equals` and boxed `Object.Equals` with matching and mismatched types;
- both receivers of `Equals(nuint)` and `Equals(nint)` in one module;
- hash codes through the comparer and the box.
