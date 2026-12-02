# Stage 440 · Base64 pin shapes

Run `npm run demo -- stage-440-base64-strings` on Windows with the .NET 10 SDK, the x86 .NET 10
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
`FastAllocateString` result, but that allocation is still an ordinary call. Its body needs
`TypeHandle.TypeHandleOf<string>()`, where `typeof(T).TypeHandle` is passed as the CoreLib
`RuntimeTypeHandle` struct, which decision 0110 reports as unsupported (CoreLib MethodDef 33150,
IL 0x0F). That is lane B's `RuntimeTypeHandle` work in #329.

Lowering the proved fresh allocation to the `AllocateString` record was tried. It gets past
`TypeHandleOf`, but argument checks then format messages through `SR.Format`, whose static
constructor reaches culture-aware comparison (ICU, #365). It also moves Stage 362's formatting
stop to `Unsafe.CopyBlockUnaligned` in `Number.WriteTwoDigits`, which needs its own lowering, so
it is left out of this stage. When those land, drop the `rejection` entries and the three cases
compare their CLR hashes.

All five kernels match the CLR in Edge, and the three Base64 cases stop at the expected location.
