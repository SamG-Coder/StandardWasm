# Stage 673 · Constrained span formatting

Run `npm run demo -- stage-673-constrained-span-formattable` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-compiles milestone (#329, #232). It covers the `constrained.` trap on the path that formats an integer into a `StringBuilder`.

## The trap

`StringBuilder.Append(int)` calls `AppendSpanFormattable<int>`. That method formats through `constrained. !!0 callvirt ISpanFormattable::TryFormat` at IL_002C, and the WinForms trapping build trapped there (@44). `DefaultInterpolatedStringHandler.AppendFormatted<T>` makes the same call.

Stages 431, 671 and 672 give primitives a receiver cell, but only for Object's slots and the generic `IComparable<T>` and `IEquatable<T>`. A non-generic CoreLib interface such as `ISpanFormattable` still stopped at -2.

## The lowering

`PrimitiveReceivers.ResolveConstrainedScalarInterface` handles a method of a non-generic CoreLib interface on int, uint, long, ulong, nint or nuint:
1. It proves the primitive's InterfaceImpl.
2. It selects CoreLib's own implementation through the primitive's nominal layout.
3. It calls that implementation on the receiver's cell, if the body takes `this` as that cell. `Int32.TryFormat` reads it only with `ldind.i4`.

The `IComparable<T>`/`IEquatable<T>` resolver shares the proof and selection (`SelectInterfaceCellBody`).

## Kernels and the next stop

An ordinary .NET library (`Fixture/Kernels.cs`). Each kernel calls `TryFormat(destination, out written, default, null)` through a generic `T : ISpanFormattable`, as `AppendSpanFormattable` does, for `int`, `uint` and `long`, plus a too-small destination.

**Trapping builds.** The runner uses trapping builds (decision 0180). CoreLib's formatting code still reaches sites other lanes diagnose, so a strict build stops early; the negative-number branch is one example. Each build must contain no method trap in the fixture, so the `constrained.` call itself compiles.

**In Edge.** Each kernel runs into CoreLib's own `TryFormat`. Each one currently stops at the trap in CoreLib's digit writer, `Number.TryUInt32ToDecStr` or `TryUInt64ToDecStr` IL_001A. There, `fixed (char* p = &MemoryMarshal.GetReference(destination))` pins a byref local taken from a span, which is the pinned-locals and spans area.

The runner asserts that each kernel either matches the CLR or stops at exactly that digit-writer trap. Once that site compiles, the kernels must match the CLR's values. Those values are recorded in `artifacts/stage-673-constrained-span-formattable/oracle.json`.
