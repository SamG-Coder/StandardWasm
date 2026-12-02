# Stage 461 · Native byte and Int32 spans

Run `npm run demo -- stage-461-native-byte-int-spans` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The fixture is an ordinary net10.0 library bundled with `System.Runtime` and the x86 CoreLib. CoreLib's
integer formatters wrap `stackalloc` memory in spans: `NumberBuffer` uses `new Span<byte>(byte*, int)`
and `NumberToStringFormat` uses `Span<int> x = stackalloc int[4]` (#273). These now compile to native views.
A native view is a span whose owner is null and whose offset is a linear-memory byte address, as native
character views already were. Element addresses, reads, writes and `Slice` scale the index by the
element size: 1 for bytes, 4 for `Int32`.

- **StackBytes:** writes and reads a `stackalloc byte[8]` view through the `ldloca; call .ctor` form,
  then reads through a slice.
- **StackInts:** `Span<int> s = stackalloc int[4]` (the `newobj` form), including `ref int` into an
  element and a slice.
- **ByteOutOfRange:** an index past the end raises `IndexOutOfRangeException`.
- **NullCharArray:** `ReadOnlySpan<char>` from a null `char[]` is the empty default span.
- **GrowInts:** `NumberToStringFormat`'s growth step. It copies a `stackalloc` `Span<int>` into a larger
  `int[]` (`CopyTo`), then assigns the array to the span (`op_Implicit(int[])`).
- **CopyTooShort:** copying into a shorter `int[]` raises `ArgumentException`.

All six results match the CLR.
