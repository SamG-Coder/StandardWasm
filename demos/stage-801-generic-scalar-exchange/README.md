# Stage 801 · Interlocked.Exchange<T> on bool

Run `npm run demo -- stage-801-generic-scalar-exchange` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

`SharedArrayPool<T>.InitializeTlsBucketsAndTrimming` runs `Interlocked.Exchange(ref _trimCallbackCreated, true)` on a
`bool` field. Since .NET 9, that binds to the generic `Interlocked.Exchange<T>(ref T, T)`, whose IL branches on
`typeof(T).IsPrimitive` and `sizeof(T)`. The JIT folds those away; here they reached the `Type.get_IsPrimitive` trap
(#232, Stage 757's stop after Stage 799).

`GenericScalarExchangeWasm` gives CoreLib's `Exchange<T>` and `CompareExchange<T>`, closed over a `bool`, `int`/`uint` or
`long`/`ulong` cell, the operation itself, as `Int32ExchangeWasm` does for `ref int`:
- read the cell;
- store the replacement (CompareExchange: only when the old value equals the comparand);
- return the old value.

Nothing runs between the read and the write, so on one Wasm agent this is the atomic operation.

[Fixture](Fixture/Kernels.cs) kernels compare with the x86 CLR in Node and Edge, as a trapping build that fires no
trap:
- `Exchange` on a `bool` instance field;
- `CompareExchange` on a `bool` local, both a miss and a hit.

The address of a static `bool` field (`ldsflda`) is still unsupported, a separate gap.

**Stage 757** gets past `SharedArrayPool`. Its next stop is an exception in SystemEvents' `User32.RegisterClassW` in
`SystemEvents.Initialize`. The ExternalException message lookup then reaches `CultureInfo.GetUserDefaultUICulture`
(G1).
