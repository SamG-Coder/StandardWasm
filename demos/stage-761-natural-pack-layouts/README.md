# Stage 761 · Natural Pack layouts

Run `npm run demo -- stage-761-natural-pack-layouts` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is from lane C2 of #329. `System.Drawing.Icon.Initialize` runs on the WinForms startup path. It declares a local of CsWin32's `ICONDIR`, which is `[StructLayout(LayoutKind.Sequential, Pack = 2)]` over three `ushort` fields. Every type with a `Pack` or a `ClassSize` was a -2, so the method's local signature failed, and the whole method was a pc -1 trap in the startup census.

`Pack = n` changes nothing when every instance field is a primitive no wider than `n`. Each field's alignment is then its own size, so the offsets, the size and the value's own alignment equal the default layout's. `ObjectLayouts` now accepts exactly that case. The same check serves managed layouts and native views (`sizeof`, pointers). A `ClassSize`, a value-type or reference field, or a field wider than `n` keeps the -2.

The fixture is an ordinary net10.0 library. The x86 CLR runs it, and Edge must return the same values:

- **`Fields`:** field reads and writes on Pack = 2, 1 and 4 values.
- **`Sizes`:** `sizeof` of each.
- **`NativeView`:** an `ICONDIR*` over `stackalloc` bytes, as `SpanReader<byte>.TryRead<ICONDIR>` reads an icon file's header.
- **`Arrays`:** an `ICONDIR[]`.
- **`RejectShifted`:** Pack = 2 over an `int`, which moves the field to offset 2. It stays a located -2.
