# Stage 379 · Field stores into address-taken struct locals

Run `npm run demo -- stage-379-frame-struct-field-stores` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

A struct local whose address escapes as an unmanaged pointer (`&s`) lives in one native frame slot
(Stage 132), so every IL access and every pointer see the same bytes. A field store into such a local
(`s.F = value`, IL `ldloca s; <value>; stfld F`) names the local without converting its address to a
pointer. Only `initobj` and `ldfld` were accepted there, so the method was rejected with -2 at the
`ldloca` (#343). Kernel32 code such as `InitializeConditionVariable(&variable)` after
`variable.Pointer = ...` hit this.

When the address feeds one `stfld` of a field defined in the same assembly, after a straight-line
computation that only pushes, converts, combines or statically computes temporaries (for example
`IntPtr.op_Explicit`), the `ldloca` becomes the slot's native address. The `stfld` then writes the
slot's bytes through decision 0071's `p->F` path. Any other consumer stays a located -2.

The fixture is an ordinary .NET Standard 2.0 library. The x86 CLR runs it as the oracle, and Node
and Edge must return its value for every kernel:

- the #343 shape: `CRITICAL_SECTION` and `CONDITION_VARIABLE` locals, with a field store before
  `&variable`
- a field store before the address escapes, a store computed from another field, and stores after
  the address has escaped
- two address-taken structs without field stores (control)

`ConditionalStore` computes its stored value across branches. It was diagnosed (-2) until Stage 892 made such an
address the slot's own native address, so the store writes the slot exactly as on the CLR. It now matches the x86 CLR
like the other kernels.
