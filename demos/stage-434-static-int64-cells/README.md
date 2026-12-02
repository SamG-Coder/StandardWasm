# Stage 434 · Static Int64 cells and 64-bit Interlocked

Run `npm run demo -- stage-434-static-int64-cells` on Windows with the .NET 10 SDK, the x86 runtime,
Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll`
natively and set `STANDARDWASM_COMPILER_PATH`.

`System.Threading.Lock.TryEnterSlow` (on the WinForms startup path) runs
`Interlocked.Increment(ref s_contentionCount)` on a static `long`. Static `int` fields whose address
is taken already live in a one-element `Int32` cell. Static `long` fields had no cell, so the
`ldsflda` fell to the native-aggregate path and was rejected.

- **Static Int64 cell:** a non-generic static `long` whose address is taken lives in a one-element
  `Int64` array, like the `Int32` cell. Every read, write and `ref long` of that field uses the cell,
  in any method. A static field of a generic class keeps its existing boundary (-2).
- **64-bit Interlocked:** CoreLib's private InternalCalls `ExchangeAdd64`, `Exchange64` and
  `CompareExchange64` get Wasm bodies over any managed `Int64` location: a static cell, an array
  element or an instance field. The location belongs to the current Wasm agent and nothing can
  suspend between the read and the write, so each body is atomic. Sums wrap as on the CLR.
- **`Unsafe.AsRef<T>(ref readonly T)` inside CoreLib:** its IL body is a placeholder,
  `throw new PlatformNotSupportedException()`, that the JIT replaces. It was compiled as written,
  so `Interlocked.Read` threw. The call is now a no-op, because the location passes through unchanged.
  The same applies to `Unsafe.As<TFrom, TTo>(ref TFrom)` between integers that share one managed
  location (int/uint, long/ulong). `Interlocked.Decrement(ref uint)` goes through it.
- **`ExchangeAdd(ref int, int)`:** CoreCLR's IL for it calls itself, because the JIT expands the
  intrinsic, so `Interlocked.Increment`, `Decrement` and `Add` on an `int` field looped forever.
  It now gets a Wasm body like `Exchange` and `CompareExchange`.
- **`uint` instance fields:** they take the same `Int32` field projection as `int` fields, so
  `ref state._state` reaches `Interlocked` (`Lock.State.Unlock`).

The fixture is an ordinary net10.0 library (the `uint` overloads are not in .NET Standard 2.0). The x86 CLR runs it as the oracle. Node and
Edge must return its value for each kernel:

- `Increment`, `Read`, `Add` (wrapping), `Exchange`, `CompareExchange` and `Decrement` on static
  fields, mixed with ordinary reads and writes of the same field
- `Increment` and `Exchange` on array elements
- `Add` on an instance field
- `Interlocked.Read` on a local and an array element
- `Decrement`, `CompareExchange` and `Increment` on a `uint` field, `uint` wrapping on a local,
  and `Decrement`/`Add` on an `int` field

`RejectGenericStaticCell` must be diagnosed (-2).
