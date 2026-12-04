# Stage 902 · Boxed enum IFormattable

Run `npm run demo -- stage-902-boxed-enum-formattable` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329) and #232. It is the third boxed-enum formatting entry, after [Stage 900](../stage-900-boxed-enum-text/README.md) (root `ToString`) and [Stage 901](../stage-901-boxed-enum-span-format/README.md) (`ISpanFormattable.TryFormat`). `IFormattable.ToString(format, provider)` on an enum box, which WinForms' type converters and object-typed formatting reach, was the dispatch site's trap.

The text entry has the dispatcher's own signature and shares Stage 901's selector and formatters:

- It reads the format string as `Enum.ToString(string)` does: null or empty is G, and one letter of G, D, X or F (either case) is that format.
- Anything else, longer strings such as "DD" included, throws the exception CoreLib's own `Enum.CreateInvalidFormatSpecifierException()` creates.
- It then tail-calls the selector, which formats with the box's enum's formatter.

As in Stages 818 to 901, the runner compiles each kernel as a trapping build (decision 0180), and every kernel must return the CLR's value.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`). Each kernel returns a checksum of the text.

| Kernel | Checks |
| --- | --- |
| `Formats` | null, empty, `D`, `x`, `F` on a non-flags enum, and `g` on a byte enum |
| `Negatives` | `X`, `D` and G on a negative sbyte enum |
| `FlagsEnum` | G on a `[Flags]` combination, `F` on `None`, and an unnamed bit |
| `Invalid` | "Y" throws `FormatException` |
| `TooLong` | "DD" throws `FormatException` |
