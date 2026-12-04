# Stage 707 · Primitive field receivers

`System.Drawing.Color`'s `GetHashCode` and `Name` call primitive instance methods on the struct's own init-only fields: `value.GetHashCode()`, `state.GetHashCode()`, `knownColor.GetHashCode()`, and `value.ToString("x")` for a color without a name. C# compiles each call as `ldarg.0; ldflda F; [one argument;] call Prim::M`.

The combined WinForms run (#232) trapped both methods at `ldflda Color::value`: a value-type field's address on a readonly struct's receiver had no binding.

## What changed

- **Init-only projection for primitive receivers.** `MethodCompiler` lets an init-only field's projection bind when `this`'s own field address is the receiver of a `call` to a CoreLib primitive's instance method (`Int64`, `Int16`, `UInt16`, `Char`, …).
  - The consumer is found straight after the address, with at most one pushed argument, and its parameter count must match.
  - Every primitive is a `readonly struct`, so the method can only read `this`, and the init-only field is never written through.
- **16-bit fields.** These have no projection kind, so for this consumer the address becomes a fresh one-element packed cell holding the field's current value (`BranchIl.FieldValueCell`, typed and emitted as `ldfld`, then wrapped).
  - Nothing between the `ldflda` and the call can change the field: at most one load or constant is pushed.
  - `Int16` receivers use `Int16Location` (`ldind.i2`); `UInt16` and `Char` receivers use `CharacterLocation` (`ldind.u2`). Their CoreLib bodies read `this` only through those loads (`PrimitiveReceivers.ConstrainedCell`).

## Checks

A trapping build (decision 0180) runs `Probe.All` in Edge. It must return the x86 CLR's value without reaching a trap.
- **A readonly struct's fields:** `long`, `short`, `ushort` and `char` `GetHashCode`, `short.CompareTo`, `ushort.Equals`.
- **`Color` hashes:** `Color.GetHashCode` combines its fields with `HashCode.Combine`, which is seeded per process, so `ColorHashes` compares only consistency. Equal ARGB colors hash equally, `Color.Red` hashes like `FromKnownColor(Red)`, and `Equals` holds.
- **`Color` names:** `Color.Red.Name` and `Color.Transparent.Name`.

The oracle also records `NamedBlue` (`Color.FromName("Blue").Name`), which is not in `All` yet. `ColorTable.TryGetNamedColor`'s named-color lookup throws in Edge, which is a separate gap from the `ldflda` row. `Color.Name` of an unnamed color reaches `Int64.ToString("x")`, whose CoreLib formatting (`FormattingHelpers.CountDigits`) is also a separate stop.

```sh
npm run demo -- stage-707-primitive-field-receivers
```
