# Stage 479 · Volatile access

Run `npm run demo -- stage-479-volatile-access` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

`Volatile.Read(ref T)` and `Volatile.Write(ref T, T)` over a primitive threw an uncaught exception
in compiled code, where the CLR just reads or writes. CoreLib implements them as
`Unsafe.As<T, VolatileT>(ref location).Value` with the `volatile.` prefix. `Unsafe.As`'s own IL body
is a `throw new PlatformNotSupportedException()` placeholder that the JIT replaces, and the
compiler had compiled that placeholder.

Calls to `Volatile.Read`/`Write` over `bool`, `char`, `(s)byte`, `(u)short`, `(u)int`, `(u)long`,
`float`, `double`, `nint` and `nuint` now become the plain `ldind`/`stind` of that width on the
managed location (`VolatileCalls`). That applies to user code (through the `System.Threading`
reference assembly) and to CoreLib's own callers. It's exact in this single-threaded module: no
other thread can observe ordering, so a volatile access is an ordinary load or store of the same
width and signedness.

The fixture is an ordinary net10.0 library:
- **StaticInt:** a static `int`.
- **LocalInt:** a local `int`.
- **ArrayElement:** an array element.
- **LongStatic:** a static `long`.
- **BoolAndShortLocals:** a `bool` local and a negative `short` local.

All five match the x86 CLR in Edge.
