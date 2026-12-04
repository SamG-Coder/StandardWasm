# Stage 894 · GDI+ text span pins

Lane D, #232, on the paint path. In the reference app's trap list, three System.Drawing.Common text methods were -2 where
they pin a `ReadOnlySpan<char>` parameter (`fixed (char* c = text)`: `ldarga; call GetPinnableReference`) and pass it
to GDI+:

| Method | Site | GDI+ input |
| --- | --- | --- |
| `Graphics.MeasureStringInternal` | IL_002A | `GdipMeasureString(…, GDIPCONST WCHAR* string, INT length, …)` |
| `Graphics.DrawStringInternal` | IL_0020 | `GdipDrawString(…, GDIPCONST WCHAR* string, INT length, …)` |
| `FontFamily.CreateFontFamily` | IL_0024 | `GdipCreateFontFamilyFromName(GDIPCONST WCHAR* name, …)` |

Lane C2's form of decision 0112 already lowers such a pin as a read-only copy (`PinCharacterSpan`, NullWhenEmpty).
But a pointer that reaches native code is admitted only for allowlisted inputs, and GDI+'s text entries weren't
on the list ([NativeInputPins.cs](../../src/PortableCompiler/NativeInputPins.cs)).

## The change

- **Counted inputs.** `GdipDrawString`, `GdipMeasureString` and `GdipMeasureCharacterRanges` take the string with a
  length. They only read it and don't keep it (gdiplusflat.h), so a copy of the view is exact.
- **Terminated input.** `GdipCreateFontFamilyFromName` reads its name up to a NUL, with no length.
  - On the CLR, a pin over part of a string reads on past the view to the string's own terminator.
  - Such a pin now carries `ToOwnerEnd` ([CharacterSpanPinWasm.cs](../../src/PortableCompiler/CharacterSpanPinWasm.cs)):
    the copy runs from the view's start to the end of its owner, then the zero unit. GDI+ then reads exactly what it
    reads on Windows.
  - For a view over a `char[]`, the CLR would read past the array, which C# leaves undefined; the copy stops at the
    array's end.

## Kernels (System.Drawing's three methods, reproduced with their exact IL shapes)

| Case | What it checks |
| --- | --- |
| `FamilyFromSpan` | `CreateFontFamily("Tahoma")`; a prefix `"Segoe UI".AsSpan(0, 5)` finds "Segoe UI", as on Windows |
| `MeasureFromSpan` | `MeasureStringInternal("Label")`: status, bounding box, fitted characters and lines; an empty span returns before the pin |
| `DrawFromSpan` | `DrawStringInternal` of a slice, "OK Cancel", drawn and compared pixel for pixel |

The runner is Stage 450's GDI+ runner. The x86 CLR runs each kernel against the real gdiplus.dll on a memory DC (no
window), and Edge must return the same value, pixel hash included.

```
npm run demo -- stage-894-gdiplus-text-span-pins --no-rebuild
```

## System.Drawing itself

Compiled from the unchanged Windows Desktop assemblies in trapping builds, `new FontFamily("Tahoma")`,
`Graphics.MeasureString` and `DrawString` no longer stop at these pins. Running them in Edge, they reach other gaps
first:
- `FontFamily` throws a managed exception;
- `MeasureString` traps in CoreLib's `Unsafe.IsAddressGreaterThan`;
- `DrawString` traps in CoreLib's `Unsafe.BitCast`.

A strict build also stops in `Enum.TryFormatUnconstrained`, `String.Format`'s span overload and
`SystemColorTracker.CleanOutBrokenLinks` (`WeakReference.TryGetTarget`). Those are reported on #232 for their owners.
