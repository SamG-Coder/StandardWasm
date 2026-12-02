# Stage 396 · Covariant array views

Run `npm run demo -- stage-396-covariant-array-views` on Windows with the .NET 10 SDK, the x86
.NET 10 runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The fixture is an ordinary net10.0 library, bundled with `System.Runtime` and the x86 CoreLib
(#334). It views reference arrays through a covariant array type (`object[] a = new Type[1];`),
which ECMA-335 allows. Through such a view the CLR checks every store and raises
`ArrayTypeMismatchException` for a mismatch.

Wasm GC arrays with mutable elements are invariant, and each reference array has its own array
type, so the compiler doesn't support these views. They used to be rejected as malformed IL (-1).
Now each one is a located -2 at the conversion (IL offset 6), found by the verification-only probe
of decision 0110:

- **TypeArrayMismatch:** a string stored into a `Type[]` viewed as `object[]`
- **ClassArrayMatch:** a matching element stored through the view
- **StringArrayMismatch:** a class instance stored into a `string[]` viewed as `object[]`

The controls `TypeArrayOwnView` and `ClassArrayOwnView` use each array through its own type, and
they match the CLR.
