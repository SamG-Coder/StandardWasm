# Stage 665 · Ref temporaries over span locals

Run `npm run demo -- stage-665-span-range-temporaries` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is from lane C2 of #329. Every WinForms form creates its default `Font`, and System.Drawing's `Font.Initialize` drops a leading `@` from the family name. Its IL takes a `ref ReadOnlySpan<char>` temporary over the span local:

```
ldloca S; stloc R; ldloc R; ldc.i4.1; ldloc R; call get_Length; ldc.i4.1; sub; call Slice; stloc S
```

A byref to a span has no managed location representation, so `Font.Initialize` was rejected at method level. The local now gets decision 0104's placeholder. Then `ByrefSpanLocals` checks three conditions:
- `R` is stored once, from `ldloca` of a span local `S`.
- Every read of `R` is a later `ldloc R`.
- Those reads are in the same straight-line run, with no branch target or handler entry between the store and the last read.

When all three hold, `R` aliases `S`'s frame slot for its whole live range, so each `ldloc R` becomes `ldloca S`. Otherwise `R` stays in use, and the placeholder check reports the located -2 as before.

The fixture is an ordinary net10.0 library. It writes the temporary as an explicit `ref` local, which the current compiler emits as the same IL. The x86 CLR runs it, and Edge must return the same values:

- **`VerticalFamily`, `PlainFamily`:** `Font.Initialize`'s `@` strip, with and without the `@`.
- **`RangeBothEnds`:** a slice that drops both ends.

These stay a located -2:

- **`RejectAcrossBranch`:** a `ref` span local read after a branch.
