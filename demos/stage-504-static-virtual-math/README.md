# Stage 504 · Generic math on closed type arguments

Run `npm run demo -- stage-504-static-virtual-math` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point
`STANDARDWASM_COMPILER_PATH` at it.

Generic math calls static interface members through a type parameter, as in
`constrained. !!T call INumber<!!T>::Min`. Each generic body is specialized, so `T` is closed at
the call. The compiler binds the call to the closed type's own implementation. When the type
doesn't implement the slot, it binds to the interface's default body with `TSelf` closed.

The fixture is an ordinary .NET 10 library. The x86 CLR runs every `Kernels` method as the oracle,
and Edge must return the same value:

- `INumber<T>.Min` and `Max` on `char` (the interface's default body), and on `int` and `uint`
  (their explicit implementations)
- `IMinMaxValue<T>.MaxValue` and `MinValue`, `+` and `<` through operator interfaces, and
  `INumberBase<T>.One`
- the `SearchValues.TryGetSingleRange<T>` shape: start from `T.MaxValue` or `T.MinValue`, then
  fold `T.Min` or `T.Max` over an array, including an empty one
- a user-defined `IScaled<TSelf>` with:
  - an implicit implementation (`Tenths`) and an explicit one (`Halves`)
  - a `static virtual` default body (`Tenths.Twice`)
  - an explicit override of that default (`Halves.Twice`)

- the `Number.TryParseBinaryIntegerHexOrBinaryNumberStyle<TChar, TInteger, TParser>` shape:
  generic parser structs (`DecimalParser<TInteger>`, `OctalParser<TInteger>`) closed over `int`
  and `long`
  - their `IDigitParser<TInteger>` bounds `TInteger` by `INumber<TInteger>`
  - their implicit or explicit static abstract members are called through `TParser`
  - this includes a generic static abstract method, `TParser.Count<TItem>`, reached through a
    MethodSpec

- CoreLib's `INumberBase<T>.CreateTruncating<uint>` into `int` and `short`. This is a generic
  static abstract method, and its body calls `TryConvertToTruncating<TResult>(value, out result)`.
- `short` out-locals, as `Number.ParseBinaryInteger<char, short>` passes them. They are written by
  a generic and a plain method, read back sign-extended, and incremented across wrap-around.

- the `Number.UInt32ToDecChars<TChar>` shape: overloaded static abstract `CastFrom` slots on a
  UTF-16 and a UTF-8 unit, writing digits backwards
  - the units are wrapper structs in an array, because a library can't implement CoreLib's
    internal `IUtfChar` on `char` or `byte`
  - CoreLib's own `uint.ToString()` runs as a kernel too, through `UInt32ToDecChars<char>` IL
    0x6D

`RejectMoreSpecificDefault` must be diagnosed (-2). There, `Quarters` implements a derived
interface that re-implements the default. The CLR would pick that more specific body, and this
compiler doesn't select between defaults yet. See
[decision 0156](../../docs/decisions/0156-static-virtual-default-bodies.md).
