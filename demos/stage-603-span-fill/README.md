# Stage 603 · Span Fill

Run `npm run demo -- stage-603-span-fill` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib fills spans with `ldloca span; <value>; call Span<T>::Fill(!0)`. The WinForms census located
these `ldloca.s` sites (#329, swarm G1):

- `Array.Fill<T>` (2): it fills `new Span<T>(array)` for value-type `T`;
- `StringBuilder.Append(char, int)` (1);
- `StringBuilder.AppendWithExpansion` (1).

`Fill` only reads the descriptor, as `Clear` does (decision 0182, Stage 560). So the span accessor
binding lowers the call to record 702, `SpanFill` (`[view, I32 value] -> []`). The value is the one
argument, in the position an indexer takes its index. `SpanFillWasm` writes the storage that every
copy of the descriptor shares:

- **Default (null) descriptor:** empty, so nothing is written, as on the CLR.
- **Managed owner:** `array.fill` over `[offset, offset + length)`. A packed i8 or i16 array keeps
  the value's low bits, as the CLR's element store does.
- **Native view (#273), byte or bool:** one `memory.fill` at the byte address.
- **Native view, char or int:** a loop of `i32.store16` or `i32.store`, since `memory.fill` only
  repeats one byte.

`Fill` never throws on the CLR, and an invalid native pointer faults as it does in
`SpanHelpers.Fill`.

The fixture is an ordinary net10.0 library. Each case hashes the whole backing store, so writes
outside the view would show:

- **Array-backed slices:** byte, bool, char (`U+FFEE`) and int (`-123456789`).
- **Stackalloc'd views:** byte, char (`U+20AC`) and int (`int.MinValue`), each filled whole and
  then in a slice.
- **FillDefault:** a default `Span<int>`.
- **ArrayFill:** `Array.Fill(byte[], byte)`, CoreLib's own caller.

All nine results match the x86 CLR in Edge.

`StringBuilder.Append(char, int)` also reaches `MemoryExtensions.AsSpan<T>(T[], int, int)`. Its
`new Span<T>(T[], int, int)` constructor is still a located -2 for another reason, so this stage does
not exercise it.
