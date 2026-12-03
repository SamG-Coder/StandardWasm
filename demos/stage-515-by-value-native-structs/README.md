# Stage 515 · By-value structs in native imports

Run `npm run demo -- stage-515-by-value-native-structs` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is [decision 0174](../../docs/decisions/0174-by-value-native-structs.md), from lane C2 of #329. Lane E's census found that WinForms' `UiaRaiseAutomationPropertyChangedEvent(provider, id, VARIANT oldValue, VARIANT newValue)` was a located -2: native thunks only lowered scalars, pointers and one-word wrappers (decision 0107).

The x86 ABI copies a by-value struct's bytes onto the argument stack, so a blittable struct now crosses as `ceil(size / 4)` i32 words in memory order. The words are built from the managed fields: narrow fields are shifted into place, floating-point fields are reinterpreted, and an 8-byte field fills two words.

The fixture is an ordinary net10.0 library. The x86 CLR runs it against Windows as the oracle, and Edge runs it through the Stage 74 host and must return its values:
- **`PointInRect`:** user32 `PtInRect(RECT*, POINT)` on the edges and outside each side, so the x and y words can't be swapped unnoticed.
- **`CurrencyLong`, `CurrencyNegative`, `CurrencyWords`, `CurrencyShorts`, `CurrencyOctets`, `CurrencyNestedParts`, `CurrencyDefault`:** oleaut32 `VarR8FromCy` with an 8-byte CY of 30,000,000,000 (both words in use), a negative one and the default. The CY is declared as one `long`, `uint`+`int`, four `ushort`s, eight `byte`s, and a nested struct.
- **`CurrencyDoubleBits`:** a `double` field, whose IEEE bits are the CY.
- **`CurrencyCompare`:** `VarCyCmp(CY, CY)`, four words, with signed ordering across the high word.
- **`VariantSize`, `VariantEmptyNoProvider`:** CsWin32's `VARIANT` as WinForms declares it. That's a sequential wrapper around an explicit union of two nested structs, which decision 0137 leaves unrepresented, so it's always `VT_EMPTY`. It is 16 bytes, measured without a declared `Size`, and crosses as four zero words. With a null provider, Windows returns `E_INVALIDARG`.

These stay a located -2:
- **`RejectBooleanField`:** the CLR marshals the `bool` field as a 4-byte `BOOL`.
- **`RejectRepresentedExplicit`:** an explicit layout with represented members keeps its bytes in explicit slots, which this step doesn't read.
- **`RejectVariantWithValue`:** writing a `VARIANT`'s `vt` is diagnosed (decision 0137), so a non-empty `VARIANT` never crosses as zeros.

The Stage 74 host gains `user32!PtInRect` and `oleaut32!VarR8FromCy`/`VarCyCmp`. Stage 365's `StructByValue` (cdecl `abs` of a FILETIME) now compiles and matches the CLR.

Not covered: reading a `VARIANT`'s contents, and host implementations of `WindowFromPoint` and `ChildWindowFromPointEx`, which now lower.
