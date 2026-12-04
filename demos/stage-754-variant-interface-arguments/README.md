# Stage 754 · Variant interface arguments

Run `npm run demo -- stage-754-variant-interface-arguments` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

After Stage 753, the native trapping WinForms build stopped at -1 at System.Windows.Forms MethodDef 13056 IL 0x07. That
method is `ToolStripItemCollection.IList.Contains(object)`, whose body is `InnerList.Contains(value)`. C# binds that to
`Enumerable.Contains<object>(IEnumerable<object>, object)` and passes the `List<IArrangedElement>` through generic
interface covariance (ECMA-335 II.9.11).

The layouts do not represent variance, so `StackDepths.CallShape` found the list not assignable to
`IEnumerable<object>` and reported -1, which ends a trapping build. The IL is valid, so `VariantInterface` now reports
a class or interface reference passed where a closed generic interface is expected as a located -2. A trapping build
turns it into a run-time trap (decision 0180). Nothing approximates the conversion.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle:
- **`ExactInterface`** searches the list through its own element type, and must match the CLR in Node and Edge.
- **`RejectCovariantArgument` and `RejectMissingValue`** reach `ContainsObject`, which has the WinForms shape. Each
  must be -2 in a strict build, and in a trapping build it must yield a trap naming `Kernels::ContainsObject`.
