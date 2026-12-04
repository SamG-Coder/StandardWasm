# Stage 693 · Constructor virtual arguments

To run it, use `npm run demo -- stage-693-constructor-virtual-arguments` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

C# initializes a struct in place: `p = new Point(x, y)` becomes `ldloca p; <x>; <y>; call Point::.ctor`. When an argument reads a virtual property, such as `size.Width` on a control, a `callvirt` sits between the pending address and the constructor call. WinForms does this in `Form.OnVisibleChanged` @116, which centers the form, and in `LayoutUtils.Stretch` @48. The WinForms discovery list (#232) has more such constructor sites on the layout and paint path.

`ValueOperands.LowerAddressUse` lets the pending address survive ordinary calls that consume only operands above it (decision 0049's snapshot receivers). A `callvirt` ended the scan, so these sites were -2.

## What changed

A `callvirt` on a temporary receiver is treated like those calls. `TemporaryCallDepth` checks that it consumes only operands above the pending address, receiver included, and that the address stays pending.

This is exact because the callee cannot name the pending location: its address exists only on the stack below the call's operands. The CLR evaluates the arguments in order before the constructor runs, and so does the compiled code.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **A local destination:** a `Pair` built from virtual getters, with arithmetic around them.
- **`System.Drawing.Point`:** as WinForms builds it.
- **A class field destination:** built from virtual getters.
- **Evaluation order:** two getters that count their calls; each sees the earlier call's side effect.
