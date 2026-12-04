# Stage 875 · Float and double formatting

`float.ToString` and `double.ToString` go through CoreLib's `Number.FormatFloat<TNumber, TChar>` (#232). WinForms uses
them to format font sizes and DPI scales. The trapping WinForms build stopped at FormatFloat IL_00E0:

```csharp
byte* pDigits = stackalloc byte[TNumber.NumberBufferLength];
NumberBuffer number = new NumberBuffer(NumberBufferKind.FloatingPoint, pDigits, TNumber.NumberBufferLength);
```

**A static-abstract argument to an in-place constructor.** The `NumberBuffer` is built in place
(`ldloca number; ...; call .ctor`). Its length argument is a `constrained. TNumber call get_NumberBufferLength`. The
in-place construction scan in [ValueOperands.cs](../../src/PortableCompiler/ValueOperands.cs) now steps over a
constrained static call as it steps over any static call: the call consumes only the operands above the pending
address, so it can't name the local.

**Grisu3's cached powers.** Grisu3 reads `ReadOnlySpan<short>` and `ReadOnlySpan<ulong>` RVA tables
(`RuntimeHelpers.CreateSpan<T>`):
- A `ReadOnlySpan<ulong>` local shares the int64 span's representation, as `ReadOnlySpan<uint>` shares int32's
  ([ManagedReferenceSignatures.cs](../../src/PortableCompiler/ManagedReferenceSignatures.cs)).
- A `short` table fills the packed 16-bit vector that `ReadOnlySpan<short>` reads with sign extension
  ([StaticPrimitiveSpans.cs](../../src/PortableCompiler/StaticPrimitiveSpans.cs)).

`Probe.All` formats with the invariant culture:
- shortest round-trip text for floats and doubles, and `"R"`;
- `"E3"` and `"E"`;
- negative zero, NaN, the infinities and `float.MaxValue`.

A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

**Not covered yet:**
- Formats with an explicit precision (`"F2"`, `"N1"`, `"G9"`) and some values (`double.Epsilon`, `double.MaxValue`)
  reach `Number.Dragon4`, which is unsupported as a whole, or an `Unsafe.As` placeholder.
- In this host, `CultureInfo.CurrentCulture` throws, so `RectangleF.ToString()` and culture-default `ToString()` do too.

```sh
npm run demo -- stage-875-float-formatting
```
