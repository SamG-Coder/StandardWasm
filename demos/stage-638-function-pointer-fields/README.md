# Stage 638 · Function pointer fields

To run it, use `npm run demo -- stage-638-function-pointer-fields` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

The WinForms discovery build (#232) trapped `NativeWindow.WindowClass.RegisterClass` at IL 0x92. That is where it passes `&windowClass` to `GetClassInfo`, and the local is CsWin32's `WNDCLASSW`, whose `lpfnWndProc` field is a `delegate* unmanaged[Stdcall]<…>`.

A local whose address goes to native code gets a native frame slot laid out by `NativeValueLayouts`. That layout knew every primitive and data pointer (`T*`), but not a function pointer field (ELEMENT_TYPE_FNPTR, 0x1b), so the whole struct was refused.

## What changed

A function pointer field is one native word, 4 bytes on wasm32, as on the x86 CLR. It is read and written with `ldind.i`/`stind.i` (`NativeValueLayouts.PrimitiveSize`). `sizeof` of a struct holding one agrees with the CLR.

With the slot laid out, `RegisterClass` reached its read of `windowClass.lpfnWndProc` (IL 0xBE) and stopped at -6, member not found. A field MemberRef resolves by comparing field signatures. Decision 0078 matched function pointer types only when both were token-free and byte-identical. `lpfnWndProc`'s type is `delegate* unmanaged[Stdcall]<HWND, uint, WPARAM, LPARAM, LRESULT>`, and each assembly encodes those struct types with its own tokens.

`BundleSignatures.MatchFunctionPointer` now compares such a signature structurally:
- **Shape:** the same calling convention and parameter count.
- **Each type:**
  - primitives and native words byte for byte;
  - pointers and byrefs by their element types;
  - class and valuetype tokens by the bundle definition they resolve to;
  - custom modifiers by type name.
- **Still unmatched:** generic instances, arrays and nested function pointers. They still report the member as not found.

Function pointers are not called here. Calling through one (`calli`) is a separate capability.

## Checks

The fixture is an ordinary net10.0 library, with a second library holding the WNDCLASSW-shaped struct. The pointer writers are managed `unsafe` methods; the local gets the same native frame slot as for a P/Invoke. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **RegisterClass's order:** set fields from the object (`lpfnWndProc` from a native word field), pass `&windowClass` to a writer, set another field, then read it all back, `lpfnWndProc` both through a pointer and by `ldloc; ldfld`. The struct and its `WindowHandle` parameter type live in a second library, so the field is a MemberRef whose function pointer signature uses tokens.
- **Layout:** `sizeof(WindowClass)` is 20.
- **Managed copy:** a copy of a struct with a function pointer field, never in a native slot, keeps the pointer value.
