# Stage 468 · Bool spans

Run `npm run demo -- stage-468-bool-spans` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib's `SearchValues.TryGetSingleRange<T>` marks the values it has seen in
`Span<bool> seen = range <= 256 ? stackalloc bool[256] : new bool[range]` (#273). `bool[]` is stored as
bytes, so `Span<bool>` and `ReadOnlySpan<bool>` now share the byte span types. A `stackalloc` buffer is a
native byte view. A `bool[]` or `byte[]` converts to a writable managed view through
`WritableByteArrayAsSpan` (record 477).

- **Stack** and **Array** take each branch of the `TryGetSingleRange` pattern, writing and reading through
  the span.
- **FromArray:** writes through `Span<bool>` show in the array.
- **ReadOnly:** a `ReadOnlySpan<bool>` over a `bool[]`.
- **OutOfRange:** an index past the end raises `IndexOutOfRangeException`.

All five results match the CLR.
