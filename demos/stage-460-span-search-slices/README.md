# Stage 460 · Span search slices

Run `npm run demo -- stage-460-span-search-slices` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The fixture is an ordinary net10.0 library bundled with `System.Runtime`, `System.Memory` and the x86
CoreLib. Each case slices a `ReadOnlySpan<char>` at a position found by searching the same span. CoreLib's
`System.Type.FilterNameImpl` does this with `name.Slice(name.LastIndexOf('+') + 1)` (#273).

The compiler already lowered `MemoryExtensions.IndexOf` and `IndexOfAny` over characters to a scalar
search loop. `LastIndexOf` and `LastIndexOfAny` now use the same loop in reverse: it starts at
`Length - 1` and stops when the index reaches -1, which the unsigned bound test catches. CoreLib's
vectorized bodies are not compiled. `EndsWith` and `StartsWith` with one character, which
`FilterNameImpl` uses to test for a trailing `*`, read one end of the span and give false for an empty span. Slice arguments may now include static calls that return a value,
such as `Math.Min`, and the span's own `Length`.

- **NestedName**, **NoSeparator**, **TrailingSeparator**, **EmptyText** and **LeadingSeparator** cover
  the `FilterNameImpl` pattern: several matches, none, one at the end, an empty span and one at the start.
- **LastOfEither:** `LastIndexOfAny` with two characters.
- **FirstIndex:** `IndexOf` as a slice start.
- **BoundedByLength:** a slice length of `Math.Min(3, text.Length)`.
- **LastIndexValue:** the search results themselves, including -1 for no match.
- **EdgeChecks:** `EndsWith('*')` and `StartsWith('*')` on matching, non-matching, single-character and
  empty spans.

All ten results match the CLR in Edge.
