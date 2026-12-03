# Stage 629 · Ranged array spans

Run `npm run demo -- stage-629-ranged-array-spans` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

On the WinForms-compiles milestone branch (#614), the native trapping WinForms build stopped at -1 at
System.Private.CoreLib MethodDef 2598 IL 0x35. That method is `String.JoinCore`, and the instruction is
`newobj ReadOnlySpan<string>::.ctor(string[], int, int)`.

Decisions 0211 and 0213 represent `Span<T>` of a value type and `ReadOnlySpan<string>` as an `(owner, start, length)`
view of `T[]`'s vector. Only the one-argument `.ctor(T[])` was lowered. For the ranged constructor,
`AssemblyBundle.Resolve` read the span's verifier key as if it were a class layout, and `MethodRange` then failed with
-1.

Swarm G1 lowered `.ctor(T[], int, int)` (commit 9bc5bd76) for both `newobj` and in-place construction, with the CLR's
range checks. This stage, from lane A, adds the following:
- **Coverage:** `ArgumentOutOfRangeException` for each bound, null arrays for both span kinds, an empty slice at the
  end, and a value-span slice whose writes land in the array.
- **The `Resolve` guard:** a span member that no lowering claims is now a located -2, not a -1 from reading the key as
  a layout.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its
value for each kernel:
- a `ReadOnlySpan<string>` slice and an empty slice at the end;
- bounds errors and null arrays;
- a `Span<Point>` slice whose writes land in the array, and its bounds error.
