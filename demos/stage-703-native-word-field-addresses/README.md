# Stage 703 · Native-word field addresses

Run `npm run demo -- stage-703-native-word-field-addresses` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for the #232 startup row `UnmanagedMemoryStream.ReadCore @20`. CoreLib's `UnmanagedMemoryStream` keeps its length in a `nuint` field and reads it with `Volatile.Read(ref _length)` (`ldflda _length` at `IL_0014`). A class's native-word field address was a `NativeIntLocation` only for `nint`; the `nuint` field was diagnosed.

`nint` and `nuint` now share the `NativeIntLocation`, as `int` and `uint` share the `Int32Location`. Signedness belongs to the loads, stores and arithmetic through the address, not to the cell, which holds the same wasm32 word either way.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) with an `UnmanagedMemoryStream`-shaped `Window`. The fixture is compiled strictly, and each kernel must return the x86 CLR's value in Edge.

| Kernel | Checks |
| --- | --- |
| `VolatileRead` | `(long)Volatile.Read(ref _length) - _position`, ReadCore's expression |
| `VolatileWrite` | `Volatile.Write(ref _length, ...)`, read back through the field and the address |
| `SignedNeighbour` | the `nint` field, which already took this path |
| `RefArgument` | `ref _length` passed to an ordinary `ref nuint` method, including unsigned wraparound |
| `NullWindow` | the address of a field of a null receiver throws `NullReferenceException` |

Before this stage, every kernel except `SignedNeighbour` stopped at -2 on the `ldflda`.
