# Stage 676 · Value union

WinForms' `PropertyStore` keeps values in `System.Private.Windows.Core`'s `System.Value`: an `object` plus an explicit-layout union. `Value.Create<T>(T value)` tests `typeof(T) == typeof(X)` and reinterprets the argument as `Unsafe.As<T, X>(ref Unsafe.AsRef(in value))`. The WinForms Edge run first trapped at `Value::Create` [System.Private.Windows.Core 0x06000984, IL 0x1B]: `ldarga` of the `bool` argument.

A bool or byte parameter's address was not a managed location:

- **Generic parameter:** a `T` resolved to `bool` or `byte` has the 8-bit frame type, which had no cell.
- **Plain `bool` parameter:** it had an `Int32` cell, which admits no `ldind.u1`.

Both are now a byte cell shared with every ordinary access to the parameter, starting as the argument, just like the 16-bit parameters (#401). A `bool` parameter's address is a `BooleanLocation`, found from the method signature, including a `T` or `!!T` resolved to `bool`. A `byte` parameter's address is a `WritableByteLocation`.

`Value(object, ulong)` starts with `Unsafe.SkipInit(out _union)`. On a value type's own field, `ldarg.0; ldflda F; call SkipInit<T>` is now three no-ops: the field keeps its contents, and the address of a field of a never-null `this` has no effect.

A struct member of exactly one scalar is that scalar at its offset ([decision 0225](../../docs/decisions/0225-single-scalar-union-members.md)). A member struct of contiguous scalars up to eight bytes, like the real `PackedColor` (`int`, `short`, `short`), is its packed bytes (0225's amendment). `PackedThreeFields` stores one with negative shorts, then reads it back as a copy, through the receiver chain `_union.ColorState.Extract()` (Stage 699), as `int` and as `ulong`. `PointThroughUnion` reads the union's first eight bytes as a `Point`, as `TryGetValue<Point>` does with `Unsafe.As<Union, T>(ref Unsafe.AsRef(in _union))`, and misses for another type.

This .NET 10 library mirrors `System.Value`: an object and a union of `bool`, `byte` and `int`, with constructors writing the union and `Create<T>` for `bool`, `byte`, `int` and `object`. It also writes through `ref` to a `bool` and a `byte` parameter. Every case matches the x86 CLR in Edge.

```sh
npm run demo -- stage-676-value-union
```
