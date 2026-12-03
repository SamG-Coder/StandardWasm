# Stage 623 · Family virtual calls

Run `npm run demo -- stage-623-family-virtual-calls` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

The plain trapping WinForms build stopped at -6 at System.Windows.Forms MethodDef 3029 IL 0x0B (#232). That method
is `Control.GetService<T>()`, which does `(T)GetService(typeof(T))`. The call is a `callvirt` on `this` to
`Component::GetService`, a `protected virtual` declared in another assembly (System.ComponentModel.Primitives).

`AssemblyBundle`'s method resolver admitted a family virtual only when the MemberRef's closed parent was the
receiver's own class. A MemberRef naming the declaring base class therefore matched no candidate. That is -6
("member not found"), which a trapping build cannot turn into a trap.

Under ECMA-335 II.10.4.6, a family virtual is accessible to a class derived from its declaring type, on a receiver of
that class. The resolver now also admits it when the caller's receiver layout inherits the declaring layout. As for
any virtual call, dispatch then selects the receiver's override. The non-virtual family path already used this
rule.

The fixture is an ordinary net10.0 library whose base class is in a second assembly. The x86 CLR runs it as the
oracle, and Node and Edge must return its value for each kernel:
- **Plain call:** the base's protected virtual through `callvirt` on `this`.
- **Generic callers:** `GetService<T>()`'s exact shape, for a service the base provides and one it does not.
- **Dispatch:** to the base body, to an override in the fixture, and over a receiver that is either.
