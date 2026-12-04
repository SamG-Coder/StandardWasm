# Stage 666 · LibraryImport string pins through Utf16StringMarshaller

Run `npm run demo -- stage-666-utf16-marshaller-pins` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is from lane C2 of #329. WinForms starts `Microsoft.Win32.SystemEvents`, whose LibraryImport stubs pin each UTF-16 string argument:

```csharp
fixed (void* p = &Utf16StringMarshaller.GetPinnableReference(name)) return __PInvoke(p);
```

Decision 0077 already lowered this pin inside CoreLib, where the marshaller is a MethodDef. From another assembly it's a MemberRef, resolved through the `System.Runtime.InteropServices` reference facade. So `Interop.Kernel32.GetModuleHandle`, `Interop.User32.CreateWindowExW` and `UnregisterClassW` were located -2 sites on the startup path. `ResourceNativeMetadata.IsTrustedUtf16PinnableReferenceRef` now checks four things:
- The reference is named `GetPinnableReference`.
- Its parent is `System.Runtime.InteropServices.Marshalling.Utf16StringMarshaller`.
- That parent resolves through a platform assembly or the InteropServices facade.
- The signature is `static char& modreq(InAttribute) (string)`.

The callee then gets the same frame-owned UTF-16 copy, and a null string passes a null pointer, as the marshaller does.

The fixture is an ordinary net10.0 library whose `[LibraryImport]` declarations generate the same stubs. The x86 CLR runs it against the real ucrtbase. Edge runs each kernel with `scripts/native-imports.mjs` as the registry and must return the CLR's values:

- **`ClassName`, `EmptyName`:** `wcslen` over a window-class-sized name, and over an empty string.
- **`WithLastError`:** the `SetLastError = true` stub shape, which clears and saves the last error around the call (`GetModuleHandle`'s shape).
