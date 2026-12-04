# Stage 824 · System.Value-shaped generic reads

Run `npm run demo -- stage-824-generic-value-reads` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft
Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at it.

After Stage 823, the Stage 852 paint path stopped at `System.Value.GetValue<bool>` @IL_0003 (System.Private.Windows.Core),
reached from the `Control` constructor's `PropertyStore` read in `AdjustWindowRectExForControlDpi`. `GetValue<T>` is

```
ldarg.0; ldloca.s 0; call Value::TryGetValue<!!0>(!!0&)
```

The local is `!!0`, closed over `bool`, so its frame type is the byte cell that bool locals and parameters share
(#232 G1b). Its address was always a `WritableByteLocation`. `TryGetValue<bool>`'s `out T` parameter is a
`BooleanLocation`, as for any `out bool`, so the verifier refused the argument. A declared `bool` local and a bool
parameter already gave a `BooleanLocation`; only a generic local closed over bool didn't.

- `SignatureTypes.Read` records a `!!N` or `!N` local that resolves to bool as a Boolean element.
- The byte-cell branch of `ldloca` gives that local a `BooleanLocation`, as it does for a bool parameter.

The cell, its storage and every other access are unchanged.

With `GetValue<T>` compiling, `TryGetValue<double>` became reachable and stopped at its `stobj !!0` @0x26F, the Point
branch's `value = Unsafe.As<Union, T>(..)`. That branch is dead for `double` after the `typeof` fold, but it is still
verified. A closed `ldobj`/`stobj`/`initobj` of `T` through a Single or Double location was a located -2, as Int32's had
been before swarm G1's change:

- `ldobj`/`stobj` become `ldind.r4`/`ldind.r8` and `stind.r4`/`stind.r8`. The verifier already admits these through
  these locations, and the store rounds an F value to the cell's width as the CLI does.
- `initobj` stores +0.0 in the float cell, as it stores zero in the Int32 and Int64 cells.

The fixture copies `System.Value`'s shape: an object tag plus an explicit-layout union, `TryGetValue<T>` choosing its
branch with `typeof(T) == typeof(X)` and `Unsafe.As`, and `GetValue<T>` calling it on its own `this`. A
`PropertyStore` reads it through `Dictionary<int, Value>`. Node and Edge must return the x86 CLR's 8 results:

- `GetValueOrDefault<bool>` for true, false and a missing key, the case that was -2;
- `int` and `long` reads, with a default for a missing key;
- a `double` read, a default for a missing key, and `TryGetValue<double>`;
- a `Point` read from the union and a `string` read from the object tag;
- `GetValue<T>` called directly on a local;
- `TryGetValue<T>` through the store, including a type mismatch and a missing key;
- `GetValue<bool>` on an `int` value, which throws `InvalidCastException`.

Before this change, the `bool` kernels stopped at a trap in `GetValue`, and the `double` kernel at a trap in `TryGetValue`.

Not covered: `TryGetValue<byte>` is still a located -2 at its `initobj !!0` through an `out byte` parameter. It isn't on the Stage 852 path.
