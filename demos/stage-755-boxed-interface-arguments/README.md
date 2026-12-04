# Stage 755 · Boxed interface arguments

Run `npm run demo -- stage-755-boxed-interface-arguments` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

After Stage 754, the native trapping WinForms build stopped at -1 at System.Windows.Forms MethodDef 25181 IL 0x10.
That method is `ToolStripPanelRow.ToolStripPanelRowControlCollection.GetEnumerator`, which does
`box List<T>.Enumerator` and then `newobj` an enumerator wrapper whose constructor takes `IEnumerator`.

`box` erases the struct's type to `ObjectReference` on the verifier's stack, so `StackDepths.CallShape` found an
object passed where `IEnumerator` was expected and reported -1, which ends a trapping build. The IL is valid: the
boxed struct implements the interface. Interface dispatch on a boxed struct is not represented, though, so
`BoxedAsInterface` now reports an `ObjectReference` passed to an interface parameter as a located -2. A trapping
build turns it into a run-time trap (decision 0180). Nothing approximates the conversion.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle:
- **`ClassEnumerator`** passes a class enumerator, and must match the CLR in Node and Edge.
- **`RejectBoxedEnumerator` and `RejectEmptyWalk`** reach `Wrap`, which has the WinForms shape. Each must be -2 in a
  strict build, and in a trapping build it must yield a trap naming `Kernels::Wrap`.
