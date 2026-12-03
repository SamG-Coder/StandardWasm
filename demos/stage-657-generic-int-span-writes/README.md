# Stage 657 · Generic `Int32` writes through native spans

Run `npm run demo -- stage-657-generic-int-span-writes` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime
and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

`"a,b".Split(',')` trapped in Edge with a Wasm `illegal cast` (lane G1b's report, decision 0180's trapping
build). `String.SplitInternal` builds a `ValueListBuilder<int>` over `stackalloc int[128]`, which is a native
view: a null owner with a linear-memory address. `ValueListBuilder<T>.Append` is generic, so its
`span[pos] = item` is `stobj !0` on the element's `Int32Location`.

The closed `ldobj`/`stobj` of an `Int32Location` became a managed-cell access. That cast the location's owner
to the `int[]` vector, and a null native owner failed the cast. Closed `Int32`/`UInt32` `ldobj`/`stobj` now
lower to `ldind.i4`/`stind.i4`, as packed 16-bit and byte ones already did. Those test for the native owner and
otherwise use the same managed element.

The fixture is an ordinary net10.0 library with generic `Put`/`Get` over `Span<T>` and `Assign`/`Read` over
`ref T`:

- **StackInts, StackUInts:** `stackalloc int` and `stackalloc uint` spans written and read through generic
  code.
- **ArrayInts:** a span over an `int[]` and a slice of it; the writes are seen in the array.
- **RefTargets:** generic refs to an `int` local, a class field, an array element and a static field.
- **OutOfRange:** a generic write past the end throws `IndexOutOfRangeException`.

All five match the x86 CLR in Edge.

Stage 647's `SplitChar`, `"a,bb,,ccc".Split(',')`, still stops strictly at `ProbabilisticMap..ctor` (lane
G1b). Its decision 0180 trapping build now runs `Split` in Edge to the CLR's result without reaching a trap.
Before this change it ended in the `illegal cast` inside `Append`.
