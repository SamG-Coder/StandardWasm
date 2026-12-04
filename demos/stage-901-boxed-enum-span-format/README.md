# Stage 901 · Boxed enum span format

Run `npm run demo -- stage-901-boxed-enum-span-format` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329) and #232. It is the second boxed-enum formatting entry; [Stage 900](../stage-900-boxed-enum-text/README.md) is the first. `string.Format` (through `ValueStringBuilder.AppendFormatHelper`) formats each argument first through `ISpanFormattable.TryFormat`, and for an enum that slot was the site's trap.

The synthesized per-enum formatters now take a format kind, matching `Enum`'s four formats (each accepted in either case, as the x86 CLR does):

- **G** (also an empty format): the declared name, a `[Flags]` combination, or else the decimal value.
- **F:** a flag decomposition, even without `[Flags]`. 3 on `{ Red = 1, Green = 2 }` is "Red, Green", and an undecomposable value is decimal.
- **D:** the decimal value, signed by the underlying type.
- **X:** the unsigned value in upper-case hex, two digits per byte of the underlying type. "x" is upper case too.

A single selector calls the box's enum's formatter. The `TryFormat` entry has the dispatcher's own signature and works as `Enum.TryFormat` does:

- It reads the format span: empty, or one letter of G, D, X or F.
- Any other format throws the exception CoreLib's own `Enum.CreateInvalidFormatSpecifierException()` creates, called as an ordinary compiled method.
- It copies the text into the destination when it fits, setting `charsWritten` and returning true; otherwise it writes nothing and returns false with `charsWritten` 0.

At `ISpanFormattable.TryFormat` dispatch sites, an enum box takes this entry instead of the trap. As in Stages 818 and 900, the runner compiles each kernel as a trapping build (decision 0180), and every kernel must return the CLR's value.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`). Each kernel returns a checksum of the text.

| Kernel | Checks |
| --- | --- |
| `General` | `{0}` for int, byte and `[Flags]` enums, and an unnamed value |
| `Letters` | `D`, `d`, `X`, `x`, `G`, `g`, `F`, `f` on one value |
| `Hex` | `X` widths for byte, short, sbyte (negative), long (negative) and int enums |
| `FlagsFormat` | `F` on a non-flags enum (decomposable and not) and on a `[Flags]` enum |
| `Decimals` | `D` on negative and unsigned values |
| `Invalid` | `{0:Q}` throws `FormatException` |
| `Destinations` | direct `TryFormat`: too short (false, 0), exact fit, and `X` |

Not covered: alignment (`{0,8}`) pads through `ValueListBuilder.Insert`, a separate CoreLib stop.
