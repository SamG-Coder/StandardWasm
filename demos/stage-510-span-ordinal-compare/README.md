# Stage 510 · Span ordinal compare

Run `npm run demo -- stage-510-span-ordinal-compare` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime
and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

`MemoryExtensions.SequenceCompareTo<char>(ReadOnlySpan<char>, ReadOnlySpan<char>)` reaches the generic
`SpanHelpers.SequenceCompareTo<T>`, whose `char.CompareTo` call on a managed element address is unsupported.
The WinForms census counted 604 blocked methods behind it, on CompareInfo's ordinal comparison path (#273).
The call now joins `CompareCharacterSpans` (record 476) as its `SequenceCompareTo` mode. The mode returns the
difference of the first differing UTF-16 units, as `char.CompareTo` does, or else the length difference. That is
the result of CoreLib's `SpanHelpers.SequenceCompareTo(ref char, int, ref char, int)`. Either view may be
managed or native.

- **Less, Greater, Equal:** one differing unit, and equal text.
- **Shorter, Longer:** an equal prefix gives the length difference.
- **Wide:** U+FFFF against `a`, an unsigned unit difference.
- **Empty:** empty against empty and against one unit.
- **Native:** a `stackalloc` char span on either side.

All eight results match the CLR.
