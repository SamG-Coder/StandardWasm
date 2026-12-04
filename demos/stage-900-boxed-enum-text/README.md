# Stage 900 · Boxed enum text

Run `npm run demo -- stage-900-boxed-enum-text` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329) and #232: WinForms formats enums constantly. This stage is the first of the boxed-enum formatting entries the coordinator ordered: root `Object.ToString` here, then `ISpanFormattable.TryFormat`, `IFormattable.ToString(format, provider)` and `$"{enum}"`. A boxed enum at a root `Object.ToString` site was the site's trap (lane C2's enum guard, Stage 643), because the root arm would print the integer where the CLR prints the name.

The CLR's `Enum.ToString()` reads the enum's names through reflection (`GetEnumInfo` and a QCall), so its body is not compiled. Instead, each enum that reachable code boxes gets one synthesized function `(object box) -> string` (`EnumFormatters`). It is registered where `box E` binds E's tag, and its body is Stage 689's name formatter (`EnumFormattingWasm`): a declared name, a `[Flags]` combination joined with ", ", or else the decimal value. The dispatcher's enum guard first sends each formatted enum box to its formatter. An enum box without a formatter (its names could not be bound) still stops at the guard. The later entries call the same formatters.

The kernels concatenate strings and so reach CoreLib methods this compiler does not support yet. The runner therefore compiles each kernel as a trapping build (decision 0180), as Stage 818 does, and every kernel must still return the CLR's value.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`). Each kernel returns a checksum of the produced text, so Edge must match the x86 CLR character for character.

| Kernel | Checks |
| --- | --- |
| `DeclaredNames` | names of int, byte, sbyte and long enums, negative values included |
| `UnnamedValues` | values with no name print as decimal, signed included |
| `FlagsCombinations` | `[Flags]` combinations, an aliased combination name, `None`, and an unnamed bit |
| `Concatenation` | `"…" + (object)enum`, through `String.Concat` |

Before this stage, every kernel trapped at the enum guard.
