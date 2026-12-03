# Stage 627 · Interface identity compare

Run `npm run demo -- stage-627-interface-identity-compare` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

With #604 and #605, the native trapping WinForms build (#232) stopped at -1 at System.Windows.Forms MethodDef 17939 IL
0x0F. That method is `Form.AfterControlRemoved`, which does `if (value == AcceptButton)`: a `bne.un.s` between a
`Control` and an `IButtonControl`. `Control` does not implement `IButtonControl`, but its `Button` subclass does, so the
two references can be the same object.

`SignatureTypes.ReferenceComparison` accepted two references only when one was assignable to the other. The pair
failed that test and the branch was reported as malformed (-1), which ends a trapping build. ECMA-335 III.1.5
(Table III.4) allows `beq`, `bne.un` and `ceq` on any two object references, and they compare identity.

The comparison now also accepts a registered class or interface layout against a registered interface layout. An
interface value is an `eqref` (decision 0091) and a class layout is a GC struct, so the emitted `ref.eq` is the CLR's
identity test. Null compares equal to null. Other unrelated reference pairs still fail as before.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its
value for each kernel:
- **The branch:** the same object, a different `Button`, a plain `Control`, both null, and a null `Control`.
- **`ceq` and its negation:** as values.
