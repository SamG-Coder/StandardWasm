# Stage 681 · EventArgs subclasses at EventArgs parameters

Run `npm run demo -- stage-681-event-args-subclasses` on Windows with the .NET 10 SDK, the x86 runtime
and Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point
`STANDARDWASM_COMPILER_PATH` at it.

WinForms' `Form.WmClose` (System.Windows.Forms MethodDef 18069) calls the protected virtual `OnClosed` and
`OnFormClosed` on its MDI children, which are other instances of its own class. It passes them a
`FormClosedEventArgs`, a class derived from `System.EventArgs`. Once lane C3b's Stage 638 made the window
procedures reachable, the WinForms trapping build stopped at IL 0x1e0 with **-1**, a malformed-IL status that
ends the build.

The protected calls themselves already compiled. The -1 came from the argument:
- A value typed `EventArgs` uses the compiler-owned `EventArgsReference` (decision 0092). That is its own
  final Wasm heap, and no class layout extends it.
- A subclass of `System.EventArgs` is an ordinary class layout, so it can't be passed where `EventArgs` is
  expected.

The IL is valid, so the compiler now reports the argument as unsupported: -2, located at the call. Both a
method call and an `EventHandler` invocation are covered. In a trapping build that becomes a trap instead of
the end of the build. Passing the subclass as an `EventArgs` value needs the `EventArgs` ABI to admit class
layouts, which this stage doesn't do.

The fixture mirrors `WmClose`: a form, its children (an override in a sealed subclass, one in a derived form,
and a closed child) and nested children. The x86 CLR runs the same DLL as the oracle. Edge must match its
3 results. The 2 `Reject*` kernels must be diagnosed -2 at the IL offset the oracle reads from their own call
instruction.
