# Stage 625 · Nested family access

Run `npm run demo -- stage-625-nested-family-access` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

After #595, the native trapping WinForms build (#232) stopped at -6 at System.Windows.Forms MethodDef 25926 IL 0x2A.
That method is `Form.ControlCollection.Add`, and the instruction is `callvirt Component::get_DesignMode` on
`_owner`, a `Form` field. `DesignMode` is a protected, non-virtual property declared in another assembly
(System.ComponentModel.Primitives), and `ControlCollection` is nested in `Form`.

`AssemblyBundle`'s method resolver admitted a family member only on the caller's own class, as Stage 623 describes.
`ControlCollection` does not derive from `Component`, so no candidate matched. That is -6 ("member not found"), which
a trapping build cannot turn into a trap.

A nested type has the access of its enclosing types (ECMA-335 II.10.4.6). It may therefore use a family member on a
receiver of an enclosing class that derives from the declaring type. The resolver now walks the caller's enclosing
classes in its own assembly. The innermost non-generic class that inherits the declaring layout becomes the
protected receiver of the call record. Stack analysis then requires the receiver on the stack to be assignable to
that class, as it already does for the caller's own class. A receiver that is not assignable is a located -2. A
generic enclosing class is not searched, so its call still fails rather than being guessed.

The fixture is an ordinary net10.0 library whose base class is in a second assembly. The x86 CLR runs it as the
oracle, and Node and Edge must return its value for each kernel:
- **`DesignMode` through `_owner`:** with the flag off, with it on, and on a derived `DialogForm` receiver.
- **A protected non-virtual method:** called through the same receiver.
- **A protected virtual:** dispatching to the base body and to `DialogForm`'s override.
- **Two levels of nesting:** `Form.ControlCollection.Entry` reading its form's `DesignMode`.
