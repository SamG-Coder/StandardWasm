# Stage 701 · Guarded constructor chains

Run `npm run demo -- stage-701-guarded-constructor-chains` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329, #232). It covers the startup trap at `System.Guid::.ctor(byte[])` @22.

## The trap

`Guid(byte[] b)` is `this(new ReadOnlySpan<byte>(b ?? throw new ArgumentNullException(nameof(b))))`: a struct constructor chained on its own receiver. The argument code tests for null:

```
ldarg.0; ldarg.1; dup; brtrue.s T; pop; ldstr "b"; newobj ArgumentNullException(string); throw
T: newobj ReadOnlySpan<byte>(byte[]); call Guid::.ctor(ReadOnlySpan<byte>)
```

`ValueOperands.LowerAddressUse` binds the pending receiver (`ldarg.0`) to its call only through argument code it can follow. It accepted straight-line code and `c ? x : y` diamonds. The guard's continuation `T` is a branch target it didn't recognise, so the call was a located -2. That's the #401 class: a constructor receiver crossing a branch.

## The rule (`ValueOperands.NullGuard`)

`dup; brtrue T; pop; …; throw; T:` is accepted as argument code when:
- **The throwing arm** runs straight-line from the `pop`. It builds its exception only from constants, strings and temporary calls or constructions, and ends in a `throw` (or, without a bundled CoreLib, the fixed `ThrowFrameworkArgument`). So it can't reach the pending location, and it never continues to the call.
- **`T`** is reached only by that `brtrue`, and is no exception-region boundary.

At `T` the tested value is on the stack as before the `dup`, and the scan continues as for straight-line code.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`): a struct `Id` whose public constructors chain to private ones through `?? throw` guards, on an array and on a string's `Length` (a call after the guard).

| Kernel | Checks |
| --- | --- |
| `ChainedWithArray` | the guarded array reaches the chained constructor |
| `ChainedWithString` | the guarded string's `Length` is the chained constructor's argument |
| `NullThrows` | a null array throws `ArgumentNullException` with `ParamName` "values" |
| `NullStringThrows` | a null string throws `ArgumentNullException` |

Each kernel compiles strictly and must match the x86 CLR in Edge. Before this change, each stopped at -2 at the chained constructor call.

**Still open on `System.Guid`:**
- `Guid(string)` @0x29 assigns `this = result.ToGuid()`, a `stobj` into the constructor receiver (#271).
- `GetHashCode`, `EqualsCore` and `TryFormatCore` use `Unsafe` struct reinterpretation and `Vector128` paths.
