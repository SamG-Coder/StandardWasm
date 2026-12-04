# Stage 794 · `isinst`/`castclass E[]` for an unsealed reference element

Run `npm run demo -- stage-794-covariant-array-tests` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

`Array.IndexOf(Array, object, int, int)` starts with `array as object[]` (IL 0x50, a #232 startup row reached from
`ArrayList.IndexOf`). The compiler accepted array casts only for sealed element types. CLR arrays are covariant (a
`string[]` is an `object[]`), but a Wasm GC array with mutable elements is invariant, so a `string[]` vector can't be
viewed as the `object[]` vector.

`ReferenceCastWasm.CovariantVector` handles an unsealed reference element E (`object`, a class or an interface):
- **The exact `E[]` vector, or null:** passes (isinst and castclass).
- **Any other array:** `unreachable`. It may be a covariant `E[]` that the CLR accepts, and the compiler never guesses.
- **Anything else:** null (isinst) or InvalidCastException (castclass), as on the CLR.

[Fixture](Fixture/Kernels.cs) kernels compare with the x86 CLR in Node and Edge, compiled as a trapping build whose
runs must not fire a trap:
- `as object[]` on an `object[]`, a string and null;
- `(Node[])` on a `Node[]`, and `as INamed[]` on a string;
- `(object[])` on a string (InvalidCastException) and on null;
- `Array.IndexOf` over an `object[]`, as `ArrayList.IndexOf` calls it.

No kernel uses a covariant array, because that traps by design. Array.IndexOf's primitive paths import CoreLib
QCalls. The runner gives them throwing stubs, and they are never called.
