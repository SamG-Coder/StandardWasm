# Stage 425 · Volatile fields in native struct layouts

Run `npm run demo -- stage-425-comwrappers-prerequisites` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is phase 1 of #448: a compiler prerequisite of CoreLib's `ComWrappers`, which `Image.FromStream`, accessibility, OLE and drag and drop all reach through WinForms. `ComWrappers.ManagedObjectWrapper` is a blittable sequential struct with a `volatile` field. C# records `volatile` as a required custom modifier in the field signature (`modreq(IsVolatile)`).

The native layout measurer (decision 0071) read that modifier byte as the field type and called the struct non-blittable. So a `ManagedObjectWrapper*` fell back to decision 0035's null-only pointer storage. `ManagedObjectWrapperHolder.AddRef()` (`_wrapper->AddRef()`) then failed stack analysis as malformed (-1, census row 48 of #401). The measurer now skips `modreq`/`modopt` prefixes (ECMA-335 II.23.2.4) in sequential and explicit layouts. No modifier changes a field's size or offset.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Edge must return its values:
- **`VolatileFieldThroughPointer`:** the `ManagedObjectWrapper` shape. A sequential struct with a `volatile int` and a `ulong` is reached through a class's pointer field, and its methods are called through the pointer (`_wrapper->AddRef()`, `_wrapper->Mark(flag)`). The kernel also reads `sizeof`.
- **`ExplicitVolatileThroughPointer`:** an explicit-layout struct with overlapping fields and a `volatile` field, written and read through a pointer.

Not covered yet (later #448 phases):
- **Calling unmanaged function pointers loaded from native memory** (vtable slots): phase 2.
- **`RuntimeHelpers.AllocateTypeAssociatedMemory`**, whose QCall takes `new QCallTypeHandle(ref RuntimeType)`. A lowering onto the module heap is ready, but CoreLib's own argument check (`ArgumentOutOfRangeException.ThrowIfNegative`) currently stops at `CompareInfo.NlsCompareString`, so it can't be verified yet.
- **CoreLib's `ComWrappers.CreateManagedObjectWrapper`**, which also needs `Span<T>` over native memory and `InlineArrayAsSpan` (#273).
