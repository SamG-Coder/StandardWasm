# Stage 760 · Native layouts with generic value fields

Run `npm run demo -- stage-760-generic-native-layouts` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is from lane C2 of #329. WinForms' startup reaches `BufferedGraphicsContext.CreateCompatibleDIB`, which takes `sizeof(BITMAPINFO)`. CsWin32 types `BITMAPINFO.bmiColors` as `VariableLengthInlineArray<RGBQUAD>`, a generic one-element struct whose field is `T e0`. `NativeValueLayouts.Measure` resolved only non-generic value fields, so `sizeof(BITMAPINFO)` and every native layout containing it were a located -2.

Measure now handles a `GENERICINST valuetype` field. It measures the generic definition's sequential layout with each type argument's size, alignment and load substituted for its `VAR n` fields. The arguments may be primitives, non-generic value types, or the enclosing definition's own type variables.

The fixture is an ordinary net10.0 library with CsWin32's definitions. The x86 CLR runs it, and Edge must return the same values:

- **`BitmapInfoSize`:** `sizeof(BITMAPINFO)` and `CreateCompatibleDIB`'s buffer size, `sizeof(BITMAPINFO) + 256 * sizeof(RGBQUAD)`.
- **`HeaderThroughPointer`:** `CreateCompatibleDIB`'s pattern of writing `bmiHeader` fields through a `BITMAPINFO*` into a `stackalloc` buffer, then reading back the raw bytes.

Not covered yet: `sizeof` of a generic instantiation itself (a TypeSpec token), a generic argument that is itself generic, and field access through the generic field (`bmiColors.e0`). Startup doesn't need these.
