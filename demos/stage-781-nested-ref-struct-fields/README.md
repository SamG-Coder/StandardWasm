# Stage 781 · Ref struct fields of ref structs

Run `npm run demo -- stage-781-nested-ref-struct-fields` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft
Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at it.

`Label.GetPreferredSizeCore` (System.Windows.Forms 8348) was a method-level trap on the WinForms startup path (G4's
startup list, #232). Its locals include `GdiCache.ScreenGraphicsScope`, a ref struct whose first field is another ref
struct, `ScreenDcCache.ScreenDcScope`. Field storage rejected any by-ref-like field type, so reading the locals
signature failed before the body. A ref struct may legally hold another ref struct, and the same rule already allowed
span fields inside a by-ref-like declaring type. `BundleLayouts` now allows a by-ref-like field in a by-ref-like
declaring type, stored as an ordinary value field, as long as the nested type holds no span or managed location. That
covers the WinForms scopes, which hold handles and class references. Escaping a ref struct is already invalid IL.

The fixture mirrors both scopes and a ref struct nested in a generic class (`RefCountedCache<,,>.Scope`). The x86 CLR
runs the same DLL as the oracle, and Edge must match its 2 results.

Not covered yet: a ref struct holding a ref struct that itself holds a `Span<T>` stays a -2 field. A ref struct field
of that shape also fails with a module-level -1 in an existing case, which predates this change.
