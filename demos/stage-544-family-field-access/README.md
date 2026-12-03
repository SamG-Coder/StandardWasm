# Stage 544 · Family field access

Run `npm run demo -- stage-544-family-field-access` on Windows with the .NET 10 SDK, the x86 runtime, Node
and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and
set `STANDARDWASM_COMPILER_PATH`.

Group "other" of the WinForms census (#329) included SafeHandle subclasses, such as
`SafeAccessTokenHandle.get_IsInvalid` and `SafeSocketHandle.TryUnblockSocket`. They stopped at
`ldfld SafeHandle::handle`, a `protected` field of a base class in CoreLib. `AssemblyBundle.ResolveField`
accepted a field from another assembly only when it was public, or `internal` with InternalsVisibleTo. It
therefore rejected every family field.

Under ECMA-335 II.10.4.6, a family field is accessible to a class derived from its declaring type. That
covers `protected` (Family), `protected internal` (FamORAssem) and, within its own assembly,
`private protected` (FamANDAssem). The compiler now admits such an instance field when the caller's own
closed class layout is the declaring layout or inherits it. It checks this once the declaring layout is
resolved. A generic class reading its own protected field through a TypeSpec MemberRef is covered too.

A nested class of a derived type also has family access on the CLR. The compiler doesn't prove it, so that
case stays a located -2 (`RejectNestedFamilyAccess`). Static family fields are unchanged.

The fixture is an ordinary net10.0 library with its base classes in a second assembly. The x86 CLR runs it as
the oracle, and Node and Edge must return its value for each kernel:
- `protected` and `protected internal` fields, written and read by a derived class;
- a `protected` reference field;
- a `protected T` field of a generic base, closed over `Int32`;
- `SafeHandle.handle`, read by a SafeHandle subclass.

SafeHandle's own constructor is a separate stop: a class-field `ldflda` at IL 0x27. That kernel therefore
never constructs the handle.
