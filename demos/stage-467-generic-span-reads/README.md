# Stage 467 · Generic span reads

Run `npm run demo -- stage-467-generic-span-reads` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

A generic body reads a `ReadOnlySpan<T>` element as `call get_Item; ldobj !T`. CoreLib's
`Any1SearchValues<T, TImpl>` constructor does this with `TImpl = short` when
`SearchValues.Create("&")` builds a one-value set. WinForms reaches it from `Control.Text` (#273, 817
census methods). The compiler fused a read-only span read only with an immediate `ldind`. It now also
accepts an `ldobj` whose `TypeSpec` closes over the span's own primitive element, which is the same read.

- **Chars**, **Shorts**, **Ints** and **Longs** read through `At<T>(ReadOnlySpan<T>, int)` over a string,
  `MemoryMarshal.Cast<char, short>`, and static `int` and `long` data. **Shorts** reads a negative value.
- **GenericClass:** a two-parameter generic class reads `values[0]` into a field, as `Any1SearchValues` does.
- **OutOfRange:** an index past the end raises `IndexOutOfRangeException`.

All six results match the CLR.
