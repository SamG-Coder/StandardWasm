# Stage 463 · Read-only span pins

Run `npm run demo -- stage-463-read-only-span-pins` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The fixture pins a `ReadOnlySpan<char>` with `fixed (char* p = &MemoryMarshal.GetReference(span))`
and only reads through `p`. CoreLib's `Number.NumberToStringFormat` pins its format string this way
(decision 0112, #273). When the compiler proves that nothing writes through the pointer, the pin gives:

- the address of a native view (a `stackalloc` span), which already lives in linear memory;
- a read-only copy of a managed view's characters on the frame's shadow stack, starting at the view's
  own offset;
- address 0 for a default span.

The cases:

- **StringView**, **StringSlice** and **StackView** read through `p[i]`, `p[i + 1]` and `p[i++]`, over a
  string, a string slice that starts at offset 1, and a `stackalloc` buffer.
- **TwoBlocks:** two `fixed` blocks that share one pinned slot, with the span kept on the stack between them.
- **DefaultSpan** and **EmptyString** pin a default and an empty view without reading.
- **WritesThrough** writes through the pointer, so the read-only pin doesn't apply. It was a located -2 until Stage 808's copy-pin with write-back for a writable `Span<char>`.

All seven results match the CLR.
