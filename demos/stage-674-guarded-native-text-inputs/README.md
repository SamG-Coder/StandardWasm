# Stage 674 · Guarded native text inputs

Run `npm run demo -- stage-674-guarded-native-text-inputs` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is from lane C2 of #329. WinForms' startup reaches `PInvoke.DrawTextEx(HDC, ReadOnlySpan<char>, ...)` in System.Windows.Forms.Primitives. It pins the span with `fixed (char* p = text)`, wraps the pointer as CsWin32's `PWSTR` and calls `USER32.dll!DrawTextExW`. The pin was a located -2 at `ldarga.s 1`.

Decision 0112's DrawTextExW amendment proves the pin read-only:

- `ReadOnlySpan<char>.GetPinnableReference()` becomes a `PinCharacterSpan`. An empty span pins to null.
- The pointer may pass through `PWSTR.op_Implicit(char*)`, whose exact body only stores it.
- `DrawTextExW`'s text is an allowlisted input guarded by `DT_MODIFYSTRING`. A managed view's copy traps on that bit, because the CLR would have written the array or string. A native view is pinned at its own address, so the write is exact.

The fixture is an ordinary netstandard2.1 library with the WinForms wrapper's shape. Each kernel draws into a memory bitmap (no window is shown) on the x86 CLR and in Edge with the Stage 74 GDI host. It returns a hash of the pixels, return values, rectangles and `LengthDrawn`:

- **`ManagedViews`:** spans over a string, a string slice and a `char[]`.
- **`MeasureAndEllipsis`:** `DT_CALCRECT`, and `DT_END_ELLIPSIS` without `DT_MODIFYSTRING`.
- **`NativeViewModifyString`:** `DT_MODIFYSTRING` on a `stackalloc` span. The ellipsized text is written in place.
- **`ManagedViewModifyString`:** `DT_MODIFYSTRING` on an array-backed span. The CLR writes the array. Edge is expected to trap (`unreachable`).

Not covered:

- A flag argument that is a local or computed value. The pin stays -2.
- Other user32 text APIs.
- Empty spans. They pin to null (`NullWhenEmpty`), but `DrawTextExW` never reads the pointer at count 0. The GDI host's results for empty text with `DT_CALCRECT` differ from Windows (a host gap, reported on #329).
- `uiLengthDrawn` under `DT_END_ELLIPSIS`, where the host reports 14 more than Windows (also a host gap).
