# Stage 423 · Native receivers in generic classes

Run `npm run demo -- stage-423-generic-native-receivers` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

WinForms' `AccessibleObject` constructor creates an `AccessibleDispatch`, which derives from `StandardDispatch<IAccessible.Interface>` (System.Windows.Forms.Primitives). That constructor stores an `ITypeInfo*` in a field and calls `_typeInfo->AddRef()`. `ITypeInfo` is a CsWin32 COM struct in System.Private.Windows.Core whose methods use `this` as its native address.

The call is a cross-assembly value-type instance call (a MemberRef), and its receiver is the native pointer. The compiler gives such a target its native-receiver body only when it already knows the struct's layout. Reached through the generic class, nothing had registered `ITypeInfo` yet, so stack analysis saw a pointer where a managed receiver was expected and reported -1 (malformed). This is the Stage 117 census site in #401 row 2, which 13 reached methods depended on. The declaring struct's layout is now registered on demand. A struct reached only through `S*` gets a value layout, as decision 0071 does for fields.

The fixture is two ordinary net10.0 libraries:
- `Interop` holds `ITypeInfo`, internal through `InternalsVisibleTo`. Its `AddRef` goes through `Unsafe.AsPointer(ref this)`.
- `Fixture` holds `StandardDispatch<T>` and two derived instantiations, one over an interface and one over `string`.

The x86 CLR runs the same DLLs as the oracle, and Edge must return its values:
- **`InterfaceInstantiation`:** two `AccessibleDispatch` objects share a type info and each adds a reference. Disposing one releases its reference.
- **`ClassInstantiation`:** the `string` instantiation adds a reference and releases it once, even when disposed twice.
