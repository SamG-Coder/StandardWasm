# Stage 705 · Readonly constructor field addresses

Run `npm run demo -- stage-705-readonly-constructor-field-addresses` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for the #232 startup row `DrawingEventArgs..ctor @24`. WinForms' `DrawingEventArgs` declares `private readonly HDC _hdc` and clears it in its constructor with `ldarg.0; ldflda _hdc; initobj HDC`. A class field's address was writable only when the field is not init-only, so the `ldflda` was diagnosed.

ECMA-335 II.16.1.2 lets an init-only field be written, and its address taken, inside an instance constructor of its declaring type. Both class-field address paths now apply that rule: the `initobj` clear and the managed field cell, which `ref` and `out` arguments use. Outside the class's own instance constructors, an init-only field's address stays read-only.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) with a `DrawingEventArgs`-shaped class over CsWin32-style readonly handle structs. The fixture is compiled strictly, and each kernel must return the x86 CLR's value in Edge.

| Kernel | Checks |
| --- | --- |
| `ClearedInConstructor` | `_hdc = default` (`ldflda; initobj`) on readonly native-word and aggregate struct fields |
| `RefInConstructor` | `ref _label` passed to a helper that writes the readonly field's members |
| `OutInConstructor` | `out _hdc` written by a `TryWrap` helper, on both of its paths |
| `GuardBeforeClear` | the `?? throw` guard ahead of the clears still throws `ArgumentNullException` |

Before this stage, every kernel stopped at -2 on the `ldflda`.
