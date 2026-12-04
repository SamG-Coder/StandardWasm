# Stage 692 · Direct calls to value-type virtual methods

To run it, use `npm run demo -- stage-692-direct-value-virtual-calls` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

WinForms' property setters compare structs with `Equals`. `Form.set_MinimumSize` and `set_MaximumSize` do `value.Equals(MinimumSize)` on `System.Drawing.Size`, and `Control.set_BackColor` does `value.Equals(Color.Empty)` on `Color`. The WinForms discovery list (#232) has nine more sites that make value-type calls the same way, including `Control.AssignParent`, `Form.ApplyAutoScaling` and `Form.UpdateFormStyles`.

C# emits `call` (never `callvirt`) on the struct's address for these. `Size.Equals(Size)` implements `IEquatable<Size>`, so it is `virtual final` in metadata. `MethodShape` gave a value-type receiver only to constructors and non-virtual methods (decision 0049). A virtual value method's receiver stayed unresolved, so every such call was -2. Overridden `ToString` and `GetHashCode` on a struct hit the same refusal.

## What changed

A `call` never dispatches, so the callee is exactly the named method, with the struct's address as `this`. That is the same ABI a constrained call (`constrained. T callvirt`) already uses for the method: it registers the body with the value type as `receiverOverride`. The direct call now registers it the same way:
- **Within an assembly:** the `MethodDef` path (`localValueReceiver`).
- **Across assemblies:** the `MemberRef` path (`directValueReceiver`).

Direct and constrained calls to one method therefore share one body. `callvirt` on a boxed value and interface dispatch are unchanged.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **Receivers:** an `IEquatable<T>.Equals` on a parameter, a local and a class field, plus `GetHashCode`.
- **Shared body:** the same `Equals` called directly and through a constrained generic method.
- **Override:** an overridden `ToString`.
- **System.Drawing:** `Size.Equals(Size)` and `Color.Equals(Color.Empty)`, as WinForms' setters call them.
