# Stage 398 · Static long spans

Run `npm run demo -- stage-398-static-long-spans` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The fixture is an ordinary net10.0 library bundled with `System.Runtime` and the x86 CoreLib (#273).
`static ReadOnlySpan<long> Table => new long[] { ... }` compiles to `RuntimeHelpers.CreateSpan<long>`
over static data, the shape CoreLib's `FormattingHelpers.CountDigits` uses on every integer
`ToString`. The cases read it:

- **Indexed, Extremes:** constant indices, including `long.MinValue` and `long.MaxValue`.
- **Length:** the element count.
- **Log2Small, Log2Large:** an index computed by `BitOperations.Log2(value)` between the span's
  address and `get_Item`, as in `CountDigits`.
- **PostIncrement, PostDecrement:** `table[i++]` and `s[i--]`, as in `Number.ParseFormatSpecifier`.
- **OutOfRange:** an index past the end raises `IndexOutOfRangeException`.

The table is a `Longs` GC array created from the module's data, like the existing `int` tables.
