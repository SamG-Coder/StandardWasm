# Stage 465 · Span comparisons

Run `npm run demo -- stage-465-span-comparisons` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime
and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

`MemoryExtensions.SequenceEqual`, `StartsWith` and `EndsWith` over two `ReadOnlySpan<char>` values
lower to one ordinal UTF-16 comparison (record 476, #273). CoreLib's generic bodies would reach
`SpanHelpers.SequenceEqual<T>`, whose `IEquatable<T>` path is a constrained call, and
`Type.FilterNameImpl` reaches them through its prefix match. `StartsWith` and `EndsWith` narrow the
left view to the right view's length, so all three compare equal-length views.

Each case reports bits: 1 for equal, 2 for starts with, 4 for ends with.

- **Equal**, **Prefix**, **Suffix** and **Neither** cover a type name and its parts.
- **Longer:** the right view is longer, so all three are false without reading.
- **EmptyRight** and **BothEmpty:** an empty right view.
- **Slices:** the left view is a string slice that starts at offset 2.
- **Native:** a `stackalloc` view on either side.
- **Ordinal:** `ß` against `SS` and a precomposed against a decomposed `é` differ, as the CLR's
  ordinal comparison says.

All ten results match the CLR.
