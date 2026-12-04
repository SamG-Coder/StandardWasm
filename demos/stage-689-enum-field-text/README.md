# Stage 689 · Enum field text

Run `npm run demo -- stage-689-enum-field-text` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms milestones (#329, #232). It covers the startup trap at System.Drawing's `Font.CreateNativeFont` @78, `constrained. FontStyle`. That method formats its `_fontStyle` field into an exception message:

```
ldarg.0; ldflda _fontStyle; constrained. FontStyle; callvirt Object::ToString
```

The trap was method-level, so `CreateNativeFont` failed on every call.

## Two gaps, two changes

**The field address.** `EnumFormatting.LowerFrame` already formats an enum's `ToString` through a local's or argument's address (`ldloca`/`ldarga`), by reading the value and formatting it (`FormatEnum`). `LowerField` now does the same for `ldflda F`: the field is read by value (`ldfld F`, the same operand), and the call becomes `FormatEnum`.

**`[Flags]` enums.** `FontStyle` is `[Flags]`, and `EnumLiteralMetadata.Read` rejected every flags enum. `EnumFormatting` now opts in. For a flags enum, `EnumFormattingWasm` adds the CLR's flag formatting after the exact-name lookup:
- **Zero:** prints the zero name, or `"0"` when there is none.
- **Combinations:** names are picked greedily from the largest non-zero value down, each when all its bits are still set, and joined in ascending order with `", "`.
- **Leftover bits:** if any bit is left over, the whole value prints as a number.

It is three unrolled passes over the sorted distinct values: whether the value decomposes, the text's length, then the text, written from the end into one `Char[]`. Other callers of `EnumLiteralMetadata.Read` keep rejecting flags enums.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) in Font's shape: a class with mutable enum fields, formatted through `ldflda`. A `readonly` field would instead be copied to a local by the C# compiler.

| Kernel | Text |
| --- | --- |
| `SingleName` | `Bold` |
| `ZeroName` | `Regular` (the zero-valued name) |
| `FlagsCombination` | `Bold, Underline` |
| `UndefinedValue` | `8` |
| `LongEnum` | a `long`-based enum's name |
| `PartlyNamed` | `Bold` plus an unnamed bit: `9` |
| `LocalCombination` | all three flags from a local (`ldloca`): `Bold, Italic, Underline` |

Each kernel compiles strictly and must match the x86 CLR in Edge. [Stage 217](../stage-217-constrained-enum-format/README.md)'s former `RejectFlags` kernel now compiles and matches the CLR too.
