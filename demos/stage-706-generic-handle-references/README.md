# Stage 706 · Generic handle references

Run `npm run demo -- stage-706-generic-handle-references` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is part of the WinForms-runs milestone (#329), for the #232 startup rows `HandleRef`1..ctor @28`, `HandleRef`1::set_Wrapper @0` and `HandleRef`1::set_Handle @0`. CsWin32 generates `System.Private.Windows.Core`'s `readonly ref struct HandleRef<THandle>` with `{ get; init; }` properties, and its constructors assign them, so C# calls the init accessors on `this`.

Three things stopped those calls:

- **Lending `this`:** Stage 694 lends a value constructor's whole value as a cell to a call of its own property setter. It matched only a MethodDef call. In a generic struct the call is a MemberRef on the self-instantiation (`call instance void HandleRef`1<!0>::set_Handle(!0)`), so the setter received the constructor's frame address and failed at its own `ldarg.0`. A MemberRef whose parent is exactly `GENERICINST VALUETYPE <own TypeDef> !0..!n-1`, naming an instance `set_` member, now lends the same way.
- **Init-only stores:** an init accessor stores to an init-only backing field. In a generic struct the `stfld` names the field through a MemberRef too, and the linked field check allowed init-only stores only in constructors. An init accessor (`void modreq(IsExternalInit)`, decision 0190) of a value type is now allowed as well, which is the other place C# writes such fields. The CLR itself does not restrict initonly stores at run time.
- **A branching argument:** `Handle = handle?.Handle ?? default` puts a two-arm diamond between `ldarg.0` and the call. The lending scan now accepts one diamond whose arms each leave one value, reusing `ValueOperands.Diamond`, as the address-use scan already does.

## Kernels

An ordinary .NET library (`Fixture/Kernels.cs`) with CsWin32-style handles. The fixture is compiled strictly, and each kernel must return the x86 CLR's value in Edge.

| Kernel | Checks |
| --- | --- |
| `FromPair` | `HandleRef(object, THandle)`: two init accessors on `this` |
| `FromInterface` | `HandleRef(IHandle<THandle>)` with a handle: the `?.` arm of the diamond |
| `FromNull` | the same with null: the `?? default` arm, then `IsNull` through `IEquatable<THandle>` |
| `ObjectInitializer` | init accessors called on a local (an object initializer) |
| `SetAccessors` | a mutable generic struct's constructor calling its own `set` accessors, one argument a compare-branch diamond |

Before this stage, every kernel stopped at -2 in a setter.
