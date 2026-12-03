# Stage 470 · Base64 pin shapes

Run `npm run demo -- stage-470-base64-strings` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

Issue #372: `Convert.ToBase64String(ReadOnlySpan<byte>, Base64FormattingOptions)` was reported as
malformed IL (-1) at IL 0x81, the `stloc` that pins `MemoryMarshal.GetReference(bytes)`. The
fixture is an ordinary net10.0 library bundled with `System.Runtime`,
`System.Runtime.InteropServices` and the x86 CoreLib. Its kernels use the three shapes that body
needs:

- **ReferencePin, ReferencePinSlice:** `fixed (byte* p = &MemoryMarshal.GetReference(span))` over
  an array-backed span, read through `p`. Decision 0105's span pin now accepts this form
  (`ldloc span; call GetReference<byte>; stloc P`) as well as `GetPinnableReference`.
- **EmptyArraySpan, DefaultSpan:** the two forms differ for an empty span. `GetPinnableReference`
  returns null, but `GetReference` returns null only for a default span; an empty span over an
  array has a valid, non-null address. The reference form pins such a span to a one-byte block.
- **StaticTableInCallee:** while a span pin is live, a callee pins a `u8` literal. The alias
  proof scans callee IL and now treats `ReadOnlySpan<T>(void*, int)` and `GetPinnableReference`
  on that local as native memory, as it already did for `Span<T>`. Inside CoreLib the span types
  are TypeDefs, which the recognizer now accepts too.

**Padded, Long, LineBreaks** call the real `Convert.ToBase64String`. They are now a located -2,
not -1. The body compiles, including decision 0111's proof for the pin of its fresh
`FastAllocateString` result, and main now lowers that allocation itself (#385, #412). The
argument checks format messages through `SR.Format`. Its static constructor reads an AppContext
switch with `bool.TryParse`. That path now compiles through culture-aware comparison and the
ordinal span compare (`SpanHelpers.SequenceCompareTo`, the previous stop) down to `SearchValues`.
It passes `ProbabilisticWithAsciiCharSearchValues<T>..ctor` (CoreLib MethodDef 14991, IL 0x2B), whose
`ReadOnlySpan<char>*` field now has a null-only layout (Stage 557), and stops at
`Ordinal.EqualsIgnoreCase_Scalar` (CoreLib MethodDef 14333, IL 0x0E): `Unsafe.AddByteOffset<ushort>`,
a located unsupported -2. When that compiles, drop the `rejection` entries and the three cases
compare their CLR hashes.

All five kernels match the CLR in Edge, and the three Base64 cases stop at the expected location.
