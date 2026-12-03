# Stage 602 · String field receivers

Run `npm run demo -- stage-602-string-field-receivers` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

`char.ToString(char)` calls CoreLib's `String.CreateFromChar`:

```
ldc.i4.1; conv.i; call String::FastAllocateString; dup; ldarg.0; stfld String::_firstChar; ret
```

The store is valid IL on a string receiver, but `System.String` is not a class layout. When no string
lowering claimed such a field access, the stack verifier's field-owner check failed and reported the
method as **malformed** (-1). A -1 also aborts a decision 0180 trapping build. It was the second
malformed stop in the trapping builds of CoreLib's ordinal string searches (Stage 600, #329).

Now a `GetField`, `SetField` or `FieldAddress` on a string receiver that no lowering claimed is a
located unsupported **-2** at the access. So a trapping build traps that method instead of failing.
The lowerings that already handle CoreLib's string fields are unchanged:

- `FreshStringMoves`;
- `StringByteViews`;
- `CoreStringConcat`.

Real support for writing `_firstChar` belongs to #502 (lane B).

The fixture is an ordinary net10.0 library:

- **Concatenated:** string concatenation, `Length` and equality never write a CoreLib string field.
  They match the x86 CLR in Edge.
- **CharToString:** `char.ToString('x')` is rejected with -2 at CoreLib's `String.CreateFromChar`
  `stfld` (IL_0009). The oracle reads the MethodDef row and offset by reflection.
