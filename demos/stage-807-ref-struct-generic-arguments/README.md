# Stage 807 · Ref struct generic arguments

Run `npm run demo -- stage-807-ref-struct-generic-arguments` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for the #232 cluster of CsWin32 window-operation wrappers. Their generic overloads declare `where T : IHandle<HWND>, allows ref struct`, and WinForms instantiates some of them with `System.Private.Windows.Core`'s `readonly ref struct HandleRef<HWND>`, for example `InvalidateRect<HandleRef<HWND>>`. [Stage 709](../stage-709-inherited-interface-defaults/README.md) cleared the class and `HWND` instantiations. A byref-like type argument was still rejected for every generic parameter, so the call to the `HandleRef<HWND>` instantiation was diagnosed.

`GenericParameters` now admits a byref-like argument when its parameter carries the `allows ref struct` permission (`AllowByRefLike`, which C# and the CLR both require). The body is then compiled like any value-type instantiation. Here, `constrained. T callvirt get_Handle` and `get_Wrapper` run the ref struct's own init-only properties. Anything a body does with a scoped `T` that has no lowering stays diagnosed. A parameter without the permission still rejects a byref-like argument.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) with CsWin32-shaped `IHandle<THandle>`, `Hwnd`, `Control`, a generic `readonly ref struct HandleRef<THandle>` and two wrappers. The fixture is compiled strictly, and each kernel must return the x86 CLR's value in Edge.

| Kernel | Checks |
| --- | --- |
| `InvalidateHandleRef` | `InvalidateRect<HandleRef<Hwnd>>` with a `Control` wrapper |
| `InvalidateNullWrapper` | the same with a null wrapper |
| `ParentRefStructs` | `SetParent<HandleRef<Hwnd>, HandleRef<Hwnd>>` |
| `MixedInstantiations` | `SetParent<HandleRef<Hwnd>, Control>` and `InvalidateRect<Hwnd>` in one program |

Before this stage, every kernel stopped at -2 at the call of the ref struct instantiation.
