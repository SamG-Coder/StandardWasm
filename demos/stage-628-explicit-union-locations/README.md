# Stage 628 · Explicit union locations

Run `npm run demo -- stage-628-explicit-union-locations` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

With #604, #605 and #608, the native trapping WinForms build (#232) stopped at -1 at System.Windows.Forms MethodDef
22333 IL 0x43. That method is `Control.ActiveXImpl.get_AmbientBackColor`. It calls `VARIANT.data`, a ref-returning
accessor in System.Private.Windows.Core, and then does `ldfld intVal` on the explicit-layout union the accessor
returns. A -1 means malformed IL, and it ends a trapping build.

The `ref` result is a managed location of the explicit union. `StackDepths` unwraps a location only for a
non-explicit value, so `GetField` compared the location itself with the union and returned -1. `SetField` did the
same for a store. The IL is valid. Overlapping explicit storage just has no representation through a location here,
as it already has none on a local, where it is a located -2.

A field access whose receiver is a location of the field's own explicit-layout value is now a located -2, which a
trapping build turns into a run-time trap (decision 0180). Nothing approximates the union. Traps are per method, so
the whole method traps.

The fixture is an ordinary net10.0 library. VARIANT's shape is in a second assembly, as in WinForms. The x86 CLR
runs it as the oracle:
- **`SequentialAccessor`** uses a ref accessor on a sequential struct, and must match the CLR in Node and Edge.
- **The `Reject*` kernels** reach `ReadUnion`, which is `get_AmbientBackColor`'s shape. Each must be -2 in a strict
  build, and in a trapping build it must yield a trap naming `Kernels::ReadUnion`.
