# Stage 556 · Arrays passed as System.Array

Run `npm run demo -- stage-556-array-reference-arguments` on Windows with the .NET 10 SDK, the x86
.NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the
last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The first trapping build of the WinForms reference app (decision 0180, #232) stopped at a -1
(malformed) in `Control.CreateControl` IL 0x46. That site passes a `Control[]` to
`ArrangedElementCollection.CopyTo(Array, int)`. Passing an array where `System.Array`, or an
interface such as `ICollection` that arrays implement, is expected is valid IL. StandardWasm keeps
arrays as Wasm array vectors (`int[]`) or object-array layouts (`string[]`), not as instances of a
`System.Array` class layout, so these calls cannot be compiled yet. They are unsupported, though,
not malformed. `StackDepths.CallShape` now reports them as a located -2 at the call. That is the
honest diagnostic, and in trapping mode the method becomes a run-time trap.

Cases, an ordinary netstandard2.0 library built as C# 7.3:
- **DirectArrays:** an `int[]` and a `string[]` used directly match the x86 CLR in Edge.
- **PrimitiveArrayAsArray, ObjectArrayAsArray:** an `int[]` and a `string[]` passed to a static
  `Length(Array)`.
- **VirtualCopyToArray:** an `object[]` passed to a virtual `CopyTo(Array, int)`, the WinForms
  shape.
- **CollectionCopyTo:** an `object[]` passed to `ICollection.CopyTo(Array, int)` on an `ArrayList`.

The four argument cases are a located -2 at their call (the oracle finds the IL offset). On main
they were a -1.
