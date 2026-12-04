# Stage 422 · Cross-assembly native struct fields

Run `npm run demo -- stage-422-cross-assembly-native-fields` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

WinForms reaches its CsWin32 structs (`WNDCLASSW`, `MSG`, `PCWSTR`, `HINSTANCE`, ...) in `System.Windows.Forms.Primitives` through `InternalsVisibleTo`. So every field access is a MemberRef into another bundle assembly. Such a field had no decision 0071 native offset (#380). Two shapes were therefore -2:
- `p->F` through a pointer
- `s.F = value` into an address-taken struct local (the #343 frame store)

The second is `NativeWindow.WindowClass.RegisterClass`, which every form goes through. A frame store whose value came from a static field load was also -2.

The fixture is two ordinary .NET Standard 2.0 libraries:
- `Primitives` holds the CsWin32-shaped structs and conversion operators, internal with `InternalsVisibleTo`.
- `Fixture` holds the kernels.

The x86 CLR runs the same DLLs as the oracle, and Edge must return its value for every kernel:
- **`RegisterClassShape`:** the `WindowClass.RegisterClass` IL shape. Stores come from a call chain (`(HBRUSH)GetStockObject(5)`), an instance field, a local, `GetModuleHandle((char*)null)` through an implicit `HMODULE` to `HINSTANCE` conversion, and a pinned class name through `PCWSTR`'s implicit conversion. Then `&windowClass` goes to a pointer callee.
- **`StaticFieldStore`:** #380 as filed, `windowClass.lpfnWndProc = staticField`.
- **`PointerWritesThenLocalReads`:** `p->F` writes, then reads of the local after its address escaped.
- **`NestedPointField`:** the nested `MSG.pt` field through `MSG*`.
- **`StoresAroundEscape`:** stores before and after a callee writes through the pointer.

`ConditionalStore` computes its stored value across branches. It was diagnosed (-2) until Stage 892 (decision 0236)
made the address the slot's own; it now matches the x86 CLR.
