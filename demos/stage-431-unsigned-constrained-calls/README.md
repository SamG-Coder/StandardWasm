# Stage 431 · Constrained calls on UInt32

Run `npm run demo -- stage-431-unsigned-constrained-calls` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

`value.CompareTo(other)` and `value.Equals(obj)` on a generic `T` compile to
`ldarga; constrained. !!T; callvirt`. For an `Int32` receiver, the compiler already calls the original
`Int32` body through the four-byte scalar cell (`Int32Location`). A `UInt32` receiver was a located
-2. CoreLib's argument guards use exactly that: `String.Insert` calls
`ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)startIndex, (uint)oldLength)`, which is on the
WinForms startup path. `UInt32` now shares the same cell. The original `UInt32.CompareTo` and
`UInt32.Equals` bodies run, so the comparison stays unsigned.

The fixture is an ordinary .NET Standard 2.0 library. The x86 CLR runs it as the oracle, and Node
and Edge must return its value for every kernel:

- `CompareTo` on `uint`, including values above `int.MaxValue`, where a signed compare would differ
- `Equals(object)` on `uint`, where a boxed `int` is not equal
- the same shapes on `int` (controls)

`RejectWideCompare` (`Int64`) must be diagnosed (-2): only the four-byte scalars share the cell.

The same change set also lets CoreLib copy characters into a freshly allocated string with
`Buffer.Memmove<char>`, as `String.Insert` and similar builders do (`FreshStringMoves`). That part has
no runtime stage yet. Every CoreLib builder that uses it still reaches another lane's stop first
(`TypeHandle.TypeHandleOf<T>` in the argument-exception path, ICU comparison), so its evidence is the
WinForms entry moving past `String.Insert`.
