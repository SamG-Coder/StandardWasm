# Stage 541 · Variant interface casts

Run `npm run demo -- stage-541-variant-interface-casts` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

`ConcurrentDictionary<TKey, TValue>.GrowTable` casts `GetUnderlyingEqualityComparer()`'s
`IEqualityComparer<string?>` to `IEqualityComparer<TKey>`. `IEqualityComparer<in T>` is
contravariant, so on the CLR the cast succeeds for any comparer of a type that `TKey` converts to.
Decision 0159 tests such casts at run time with generic variance, and dispatches calls through the
variant interface to the implementation the object actually has.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge
must return its value for each kernel. Every cast goes through `object`, so the stack type proves
nothing. The kernels cover:
- **GrowTable's shape:** an `IEqualityComparer<object>` cast to `IEqualityComparer<Key>`, then used
  for `Equals` and `GetHashCode`.
- **Failing casts:** `isinst` returns null and `castclass` throws `InvalidCastException`.
- **`out` slots:** `IProducer<Dog>` as `IProducer<Animal>`, `IProducer<IShape>` and
  `IProducer<object>`, and a narrowing that fails.
- **`in` slots:** `IConsumer<Animal>` as `IConsumer<Dog>` and `IConsumer<IShape>` as
  `IConsumer<Circle>`, and a widening that fails.
- **String:** `IProducer<string>` as `IProducer<IComparable<string>>`.
- **Exact match:** an exact `IEqualityComparer<string>`.

`RejectArrayArgument` must stay a located -2: array covariance in a variant argument is not
modelled.
