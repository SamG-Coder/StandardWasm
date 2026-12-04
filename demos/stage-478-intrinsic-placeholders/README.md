# Stage 478 · Intrinsic placeholders

Run `npm run demo -- stage-478-intrinsic-placeholders` on Windows with the .NET 10 SDK, the x86 .NET
10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Many CoreLib JIT intrinsics have a placeholder IL body that only calls the method itself with the
same arguments: `ldarg 0..n-1; call <self>; ret`. The JIT replaces the call, so the body never runs
on the CLR. Compiled as written, it recurses forever. Lane A found `Interlocked.ExchangeAdd` and
`MemoryMarshal.GetArrayDataReference`.

After every lowering pass, a CoreLib method whose records are still exactly that shape
(`SelfCallPlaceholders`) is handled in one of two ways:
- **No-op:** `Interlocked.MemoryBarrier`, `Volatile.ReadBarrier`/`WriteBarrier` and
  `Thread.FastPollGC` compile to `ret`. That is exact in this single-threaded module: no other thread
  can observe memory ordering, and the collector never needs a safe point.
- **Located -2:** any other such method is a -2 at its self call, so its callers get an explicit
  diagnostic instead of an endless recursion.

Queries that fold to constants (`IsSupported`, `IsHardwareAccelerated`) no longer call themselves by
then. User code that calls itself unconditionally is a real infinite recursion and isn't touched.

The fixture is an ordinary net10.0 library:
- **MemoryBarrier, BarrierLoop:** `Interlocked.MemoryBarrier` around writes and reads of a static
  field.
- **ArrayDataReference:** `MemoryMarshal.GetArrayDataReference`. A user call is lowered at the call
  site, so the self-calling body is never compiled.
- **ReciprocalEstimate:** `Math.ReciprocalEstimate`, a self-calling placeholder. It used to compile to an
  endless recursion. It was then the located -2 at CoreLib's self call (IL 0x01). Since Stage 776,
  IntrinsicEstimates writes its exact `1 / x` body.

All four match the x86 CLR in Edge.
