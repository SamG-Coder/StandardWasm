# Stage 709 · Inherited interface defaults

Run `npm run demo -- stage-709-inherited-interface-defaults` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for the #232 cluster of CsWin32 window-operation wrappers: `PInvokeCore.GetWindowLong`, `SendMessage` and `MapWindowPoints`, and `PInvoke.SetParent`, `SetFocus`, `InvalidateRect`, `SetTimer`, `GetAncestor`, `ScrollWindowEx`, `SHAutoComplete` and `IsWindowEnabled`. Each is a generic `T : IHandle<HWND>` overload. It calls `constrained. T callvirt get_Handle` for the P/Invoke and then `constrained. T callvirt get_Wrapper` to keep the owner alive. `IHandle<THandle>.Wrapper` is a default interface method, `object? Wrapper => this`. `HWND` and `Control` implement `Handle` and inherit `Wrapper`.

ECMA-335 III.2.1: when a value type does not implement the method itself, `constrained.` boxes the value and calls through the box, so the default body sees the box as `this`. Three things were missing for a value type that inherits a default body:

- **`constrained. T callvirt` with a value T** (`T = HWND`): `ConstrainedValueCalls` diagnosed it. For a method without arguments, the receiver address is the top of the stack, so the prefix now becomes `ldobj T; box T` and an ordinary interface call on the box (`LowerDefaultBody`). This applies only when `InterfaceSlots.SelectBody` finds that T's own methods and explicit implementations leave the slot to the interface's body.
- **Interface dispatch reaching a boxed value** (`T = IHandle<HWND>`, which is how WinForms' generic callers instantiate the wrappers): the dispatcher trapped its aggregate-box arm (the "for some receiver types" trap). The arm now calls the default body, registered as a class receiver's default is, with the box itself as `this` (`AggregateBoxing.DefaultBodyArm`).
- **A box consumed by a one-argument interface call** (`((I)value).M()`, and the lowering above): the box is now typed as the call's interface receiver, as Stage 780 types a box stored to an interface slot (`AggregateBoxAssignments`).

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) with a CsWin32-shaped `IHandle<THandle>`, an `HWND`-like struct, a `Control` class and a generic `SetParent<T1, T2>`. The fixture is compiled strictly, and each kernel must return the x86 CLR's value in Edge.

| Kernel | Checks |
| --- | --- |
| `ControlAndHandle` | `SetParent<Button, Hwnd>`: a class with explicit `Handle` and the struct; both inherit `Wrapper` |
| `HandleAndControl` | the struct as the first argument |
| `OverridingValue` | a struct that overrides `Wrapper` keeps its own body |
| `InterfaceTyped` | `SetParent<IHandle<Hwnd>, IHandle<Hwnd>>`, with a boxed `Hwnd` reaching the dispatcher |
| `BoxedDefault` | `((IHandle<Hwnd>)value).Wrapper` returns the box |
| `BoxIdentity` | the default body's `this` is the same box the caller holds |

Before this stage, the first three kernels and `BoxedDefault` were -2 at compile time, and `InterfaceTyped` and `BoxIdentity` trapped at run time in the dispatcher.

Not covered: passing a `ref struct` (CsWin32's `HandleRef<HWND>`) as a generic argument, which is a separate limit.
