# Stage 656 · `default(T)` in generic code

Run `npm run demo -- stage-656-generic-default-locals` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime
and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

C# compiles `default(T)` in generic code to `ldloca x; initobj !!0`. Lane G's WinForms trapping build (#232)
reaches this in seven CoreLib methods, all located -2 at the `ldloca`:

- `SpanHelpers.Contains`, `IndexOf` and `Replace`, as `default(T) != null`;
- `ThrowHelper.IfNullAndNullsAreIllegalThenThrow`;
- `AsyncLocal<T>.Value` and `IAsyncLocal.OnValueChanged`;
- `Vector64.Equals`.

When `T` closes over `int`, `long`, an enum, a struct or a reference type, the existing paths already compiled
this. When it closes over `byte`, `bool`, `char`, `short`, `double` or `nint`, the local is a primitive that
has no managed cell. The `ldloca` (`byte`, `bool`, `double`) or the `initobj` (`char`, `short`, `nint`) was
then a located -2.

The pair is now folded before any address is taken (`ScalarDefaults`). `ldloca x` immediately followed by
`initobj T` of `x`'s own storage type becomes the typed zero stored to `x`, which is exactly what `initobj`
does to a primitive. The fold doesn't apply to a branch into the `initobj`, a different type, or any other
use of the address.

The fixture is an ordinary net10.0 library. `Default<T>()` returns `default(T)` and `CanBeNull<T>` boxes it
(`default(T) == null`), each instantiated over:

- `int`, `byte`, `bool`, `char`, `short`, `long`, `double` and `nint`;
- an enum, a struct, `KeyValuePair<int, string>` and `Range`;
- `object`, an interface, an array and a class.

`DefaultNullable` and `HolderValues` cover `int?` and `default` in a generic class. Every case matches
the x86 CLR in Edge, except the one below.

**BoxArray** (`T` is `int[]`) still stops at a `box !!0`, not at `default(T)`, and the runner checks it is located -2
at the `box` [row 2, IL_0009]. **NullTests** includes `CanBeNull<int?>`, which was located -2 there too until
[Stage 702](../stage-702-nullable-box-null-tests/README.md) read `hasValue` for a `Nullable<T>` box that only meets a
null test.
