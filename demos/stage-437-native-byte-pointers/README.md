# Stage 437 · Pointers to native byte spans

Run `npm run demo -- stage-437-native-byte-pointers` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

CoreLib's number formatter keeps its digits in `Number.NumberBuffer`, a ref struct whose
`Span<byte> Digits` always comes from `stackalloc`. `NumberBuffer.DigitsPtr` is
`(byte*)Unsafe.AsPointer(ref MemoryMarshal.GetReference(Digits))`. This stage compiles that
shape:

- **`MemoryMarshal.GetReference(Span<byte>)`:** the writable overload now takes the same
  `(owner, offset)` byte location as the read-only one.
- **`Unsafe.AsPointer(ref byte)` over a byte location:**
  - a null location gives the null pointer;
  - a native-backed location (null owner, as over `stackalloc` or a pointer span) gives its
    linear byte address;
  - managed memory has no linear address, so a location with a traced owner traps explicitly.
    CoreLib never builds `Digits` over an array.

The fixture is an ordinary net10.0 library with a `DigitBuffer` ref struct shaped like
`NumberBuffer`. The x86 CLR runs it as the oracle, and Node and Edge must return its value for
each kernel:

- `PointerSpan`: digits over a `stackalloc` pointer, read back through `DigitsPtr`
- `StackallocSpan`: a `stackalloc` span, written through `DigitsPtr` and summed through the span
- `OffsetSpan`: a span starting three bytes in; the pointer is offset 3 and writes land there
- `NullSpan`: an empty span over the null pointer, giving a null `DigitsPtr`
