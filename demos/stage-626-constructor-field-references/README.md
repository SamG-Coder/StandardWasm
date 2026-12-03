# Stage 626 · Constructor field references

Run `npm run demo -- stage-626-constructor-field-references` on Windows with the .NET 10 SDK, the x86 runtime, Node
and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

After #604, the native trapping WinForms build (#232) stopped at -1 at System.Private.CoreLib MethodDef 15178 IL 0x40.
That is `System.Buffers.ProbabilisticMap..ctor`. Its `ref uint charMap = ref _e0;` is `ldarg.0; ldflda _e0; stloc.1`.
A -1 means malformed IL, and it ends a trapping build.

In a value-type constructor whose receiver has no other lowering, `ldarg.0` becomes `LoadConstructorAddress`. No
field-address lowering claims `ldflda` on that receiver, so the record kept its raw `FieldAddress` kind. Only Stage
143's `p->F` through a native pointer uses that kind, and stack analysis handles it before the general transitions.
Every other raw `FieldAddress` fell through `StackDepths.Transition` as a no-op. That left the receiver's type on the
stack as if it were the field's address, and the `stloc` into the `ref uint` local found a type it could not assign.

A raw `FieldAddress` reaching `Transition` is now a located -2, which a trapping build turns into a run-time trap
(decision 0180). The address of a constructor's own field has no representation yet, and nothing approximates it.
Traps are per method, so the whole constructor traps.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle:
- **`DirectFields`** builds a two-word map by assigning fields directly, and must match the CLR in Node and Edge.
- **`RejectOwnFieldReference` and `RejectEmptyMap`** construct `CharacterMap`, ProbabilisticMap's shape. Each must be
  -2 in a strict build, and in a trapping build it must yield a trap naming `CharacterMap::.ctor`.
