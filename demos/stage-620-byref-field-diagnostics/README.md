# Stage 620 · Byref field diagnostics

Run `npm run demo -- stage-620-byref-field-diagnostics` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

The trapping WinForms build on main stopped at status -6, "member not found", in CoreLib MethodDef 7401 IL 0x12
(#232). That method is `ReadOnlySpan<T>(T[] array)`, and its `stfld _reference` stores into a `ref T` field.
Object layouts do not represent byref fields, and field signature matching cannot compare a `ref T` type. A field
reference that named the existing field therefore matched nothing and was reported as missing metadata. That is
-6, which stops a trapping build.

`AssemblyBundle.ResolveField` now separates the two cases. When a field with the referenced name exists but is a
byref field, it reports -2, a located unsupported operation that trapping builds turn into a trap. A name that
matches no field, or a field whose type truly differs, is still -6. That is the CLR's MissingFieldException (see
Verify's `PrimitiveGenericCases`).

A trapping build turns that -2 into a trap (decision 0180). When the trap's site is exactly the field access, its
message names the field and says why:

```
StandardWasm cannot compile 'System.ReadOnlySpan`1::.ctor' (System.Private.CoreLib, MethodDef 0x06001ce9) uses an
unsupported operation at IL_0012: 'System.ReadOnlySpan`1::_reference' is a byref field (ref T), which StandardWasm
does not represent (StandardWasm status -2). The method fails on every call.
```

`ResolveField` records the refused field (`BundleImages.ByRefField*`). The message uses that record only when the
site instruction is a `ldfld`, `ldflda` or `stfld` of the same MemberRef in the same assembly, so it never describes a
different failure.

Real support for byref fields would mean representing a managed byref inside a GC struct. Spans are compiler-owned
views (lane B), so this stage only diagnoses.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle:
- **`GenericValueField`** reads and writes an ordinary generic struct field through the same TypeSpec MemberRef
  path, and must match the CLR in Node and Edge.
- **`RejectRefFieldStore` and `RejectRefFieldOverArray`** use a generic ref-field struct, as the span constructor
  does, and must be diagnosed with -2. `RejectRefFieldStore` fails at the field access itself, so its trap
  message must name `RefBox`1::Item` as a byref field. `RejectRefFieldOverArray` first fails earlier, storing the
  ref struct that holds an array-element address (`stloc`, IL 0x13), and its trap message correctly names no
  field.
