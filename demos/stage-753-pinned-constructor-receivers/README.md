# Stage 753 · Pinned constructor receivers

Run `npm run demo -- stage-753-pinned-constructor-receivers` on Windows with the .NET 10 SDK, the x86 runtime, Node
and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

After the Census reference closure, the native trapping WinForms build stopped at -1 at System.Private.CoreLib
MethodDef 345 IL 0x01. That method is `Interop.Kernel32.TIME_ZONE_INFORMATION..ctor`, which does
`fixed (TIME_ZONE_INFORMATION* to = &this)`. In IL that is `ldarg.0; stloc.0` into a pinned byref local.

In a value constructor whose receiver has no other lowering, `ldarg.0` is `ConstructorAddress`. It names argument
zero for the constructor's field stores, and it is not an addressable location. `StackDepths`' `Store` found it not
assignable to the pinned local and reported -1, which ends a trapping build.

The IL is valid, but the pinned receiver has no representation, so the store is now a located -2. A trapping build
turns it into a run-time trap (decision 0180). Nothing approximates the pin. Traps are per method, so the whole
constructor traps.

The fixture is an ordinary net10.0 library with unsafe code. The x86 CLR runs it as the oracle:
- **`FieldCopy`** copies the same fields one by one, and must match the CLR in Node and Edge.
- **`RejectPinnedReceiver` and `RejectDefaultSource`** construct `ZoneInformation`, which has CoreLib's shape. Each
  must be -2 in a strict build, and in a trapping build it must yield a trap naming `ZoneInformation::.ctor`.
