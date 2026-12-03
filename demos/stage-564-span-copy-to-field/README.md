# Stage 564 · Span CopyTo a field array

Run `npm run demo -- stage-564-span-copy-to-field` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

`StringBuilder(string value, int startIndex, int length, int capacity)` copies its first chunk with
`value.AsSpan(startIndex, length).CopyTo(m_ChunkChars)`:

```
ldloca.s 0                     // ReadOnlySpan<char>
ldarg.0
ldfld char[] m_ChunkChars
call Span<char>::op_Implicit(char[])
call ReadOnlySpan<char>::CopyTo(Span<char>)
```

Swarm G1 found this site on #329. It stopped 12 reached WinForms methods. `ReadOnlySpan<char>.CopyTo`
into a `char[]` was already lowered when the destination was a local. Now it can also be a field
of a loaded object. `ldfld` only reads a reference, so it cannot replace the source span before
the copy. The copy keeps CoreLib's semantics: a destination that is too short raises
`ArgumentException`.

Cases:
- **CopyIntoField, CopyWholeString:** a slice of a string, or all of it, copied into a field array
  that is the same size or larger.
- **DestinationTooShort:** an 8-character source into a 4-element field throws
  `ArgumentException`, which is caught.

On main, all three were a located -2 at the `ldloca`. They now match the x86 CLR in Edge.
