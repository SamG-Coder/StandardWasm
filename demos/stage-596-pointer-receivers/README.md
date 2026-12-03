# Stage 596 · Pointer receivers

Run `npm run demo -- stage-596-pointer-receivers` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

The WinForms trapping build (#232, decisions 0180 and 0196) stopped at a -1 (malformed) in
CoreLib's `Marshal.StructureToPtr` IL 0x1D, which calls
`RuntimeHelpers.GetMethodTable(structure)->HasInstantiation`. That is a value-type method called
with an unmanaged pointer (`MethodTable*`) as its receiver; C# emits the same for `p->M()` on an
`S*`. The IL is valid but unverifiable (ECMA-335 III.1.8.1.2.3).

A non-virtual value-type method takes its receiver by value here (decision 0049), so
`StackDepths.CallShape` saw a native pointer where the struct was expected and reported a
mismatch. A native address cannot become that receiver, so the call is now a located -2
(unsupported) at the call. A trapping build traps the method.

Cases, an ordinary netstandard2.0 library built as C# 7.3:
- **ValueCall:** a value-type method on a value matches the x86 CLR in Edge.
- **StructureToPointer:** `Marshal.StructureToPtr` of a sequential class is a located -2 at
  CoreLib's `Marshal.StructureToPtr`, at the `MethodTable.get_HasInstantiation` call (the oracle
  finds the row and IL offset by reflection). On main it was a -1 there.

A C# `p->M()` on a pointer to a local struct with a native layout is already lowered (native
receivers), so this stage uses the CoreLib case that WinForms reaches.
