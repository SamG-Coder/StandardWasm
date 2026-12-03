# Stage 582 · Array.Copy through locals

Run `npm run demo -- stage-582-array-copy-locals` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Swarm group G5 of #329 (census `call (linked target or signature): System.Array::Copy`).
`byte[]`, `bool[]` and `sbyte[]` share one Wasm vector, and so do `char[]`, `short[]` and
`ushort[]`. The CLR throws `ArrayTypeMismatchException` when `Array.Copy` crosses those types, so
[decision 0105](../../docs/decisions/0105-benchmark-structure-members.md) lowers a packed copy only
when the instructions that produce both arrays prove the same element type. It accepted only
`ldfld`, `ldsfld` and `newarr` directly before the call. An array in a local, which is how C#
usually writes `var destination = new char[n]; Array.Copy(source, destination, n)`, and
array initializers were -2, and so were CoreLib's own MethodDef calls, such as
`StringBuilder.set_Length` (11 census methods).

The amendment to 0105 proves a local when it is not a parameter, its address is never taken, and
every store to it comes from a proving producer: a field, `newarr`, an array initializer, or
CoreLib's `GC.AllocateUninitializedArray<T>`/`AllocateArray<T>`.

Cases:
- **FieldToLocal, LocalToLocalWithOffsets:** `char[]` copies into and between locals.
- **InitializedBytes, Booleans:** RVA-initialized `byte[]` and `stelem`-initialized `bool[]` sources.
- **ReassignedLocal:** a `short[]` local assigned on two paths, both proved.
- **OverlappingSelfCopy:** source and destination are the same local.
- **MismatchedElements:** `char[]` into `ushort[]` stays a located -2 at the call. The CLR throws
  `ArrayTypeMismatchException`, which the shared vector cannot reproduce without the proof.
- **UnprovedLocal:** a local assigned from an ordinary method's result stays a located -2.

On main, all eight were -2 at the `Array.Copy` call. The six compiled cases now match the x86 CLR
in Edge, and the two diagnostics are located at their calls. `StringBuilder.set_Length` gets past
its `Array.Copy` (natively probed). Its next stop is `StringBuilder.Append(char, int)` IL 0x32
(`ldloca` of a span local), so this stage can't run it end to end yet.
