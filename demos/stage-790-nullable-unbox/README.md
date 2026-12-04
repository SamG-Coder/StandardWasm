# Stage 790 · `isinst` and `unbox.any` Nullable<T>

Run `npm run demo -- stage-790-nullable-unbox` on Windows with the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge.

C# compiles `obj as int?` to `isinst Nullable<int>; unbox.any Nullable<int>`, and `(int?)obj` to
`unbox.any Nullable<int>`. WinForms' `Application.GetSystemColorModeInternal` reads the AppsUseLightTheme registry
DWORD this way (IL 0x20, a #232 startup row). The compiler diagnosed every box, unbox or type test whose operand is a
`Nullable<T>`.

The CLR never boxes a `Nullable<T>` itself: boxing gives null or a boxed T. So `NullableBoxing` lowers these
instructions as follows:

- **`isinst Nullable<T>`** is exactly `isinst T`.
- **`unbox.any Nullable<T>`** gives:
  - for null, the default `Nullable<T>` (a null snapshot, `HasValue` false);
  - for a boxed T, a `Nullable<T>` snapshot `[true, value]`;
  - for any other object, `InvalidCastException`, from `unbox.any T`'s own check. An enum and its underlying integer
    unbox to each other, as on the CLR.

Only primitive and enum T are lowered. A struct T (`obj as Point?`) keeps its -2, and `RejectStruct` checks that.
`box Nullable<T>` is unchanged.

[Fixture](Fixture/Kernels.cs) kernels, each compiled as the module's only export and compared with the x86 CLR in
Node and Edge:

- `as int?` on a boxed int, null, a string and a boxed long;
- `(int?)obj` on a boxed int, null, and a string (`InvalidCastException` caught);
- `as SystemColorMode?` (enum T);
- the WinForms registry shape, inside try/catch.
