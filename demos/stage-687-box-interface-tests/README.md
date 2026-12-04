# Stage 687 · Boxed interface tests

Run `npm run demo -- stage-687-box-interface-tests` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-compiles milestone (#329, #232). It covers the startup trap at `DefaultInterpolatedStringHandler.AppendFormatted` @32 (`isinst System.IFormattable`).

## The trap

`AppendFormatted<T>(T value)` tests `value is IFormattable` as `box !!0; isinst IFormattable`. The boxed value is typed `Object`. Under decision 0110, an `Object`-typed value may hold a runtime type descriptor, so the runtime interface test was a located -2, for every `T`.

## The fix

**Value types fold at link time.** For a closed value type `T`, the CLR's JIT decides the test when it compiles the instantiation: a box is never null, so the result is the box when `T` implements `I`, variance included, and null otherwise. `BoxInterfaceTests` folds it the same way:
- **Before `brtrue`/`brfalse`** (the common shape): the value is popped, and the branch becomes always or never taken.
- **When the result is kept** and `T` implements `I`: the `isinst` retypes the box to `I` (`WidenReference`, no run-time test).
- **When the result is kept** and `T` doesn't implement `I`: the value is popped and null is pushed.

Enums (their interfaces come from `System.Enum`), `Nullable<T>` (boxing null gives null) and byref-like values keep the existing path.

**Reference types keep the runtime test.** A class `T` whose values may hold a descriptor keeps it, under one new condition. `RuntimeInterfaceTests.Bind` binds a checked interface test only when no descriptor type (`RuntimeType`, `RuntimeAssembly`, `RuntimeModule`) implements the interface. Its membership function matches no descriptor heap, so a descriptor gives null or `InvalidCastException`, as on the CLR. The decision 0110 guard now admits that case.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`).

| Kernel | Checks |
| --- | --- |
| `Primitives` | `is IFormattable`, then `is IComparable`, on `int`, `long`, `bool` and `char` |
| `Structs` | a struct with neither interface, and one implementing `IFormattable` |
| `KeptResult` | `value as IFormattable` stored, then tested for null, for both structs and `int` |
| `DescriptorReceiver` | `typeof(Plain)` widened to `object`, tested with `is IFormattable` directly and through a generic `object` `T` (false), beside a boxed `int` (true) |

Each kernel must match the x86 CLR in Edge without reaching a trap. The first three fold completely, and their modules are about 1–1.5 KB. These small kernels compiled before too: their reach doesn't trigger decision 0110's descriptor widening, so the runtime test applied. `DescriptorReceiver` checks the answer for a descriptor held in an `object`.

The -2 itself reproduces only with CoreLib's full formatting reach. I checked it with trapping builds of `$"{x}"` for `int`, `long`, an enum, structs, `object` and an `IFormattable` class: before this change every build trapped `AppendFormatted` at IL_0020, and after it none does. Interpolation still stops at `SharedArrayPool<T>.Rent`, so it isn't a kernel here.

**Not covered here:**
- **Interpolation as a whole:** `$"{x}"` also rents its buffer from `SharedArrayPool<T>.Rent`, which is on lane G4's startup list.
- **Interface calls on the kept result:** for example `formattable.ToString(null, null)` on a box, which reaches dispatcher site traps.
