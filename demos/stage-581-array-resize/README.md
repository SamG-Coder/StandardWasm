# Stage 581 · Array.Resize locations

Run `npm run demo -- stage-581-array-resize` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Swarm group G5 of #329. `Array.Resize<T>(ref T[], int)` compiled only for `ref instanceField` with
a primitive T (decision 0105). [Decision 0191](../../docs/decisions/0191-array-resize-locations.md)
covers the shapes the WinForms census reaches: static fields, locals, reference elements, generic
`T`, and CoreLib's own calls.

Cases:
- **StaticReferenceField:** `ref s_list` with a generic-class element and a size expression that
  rereads `s_list`, the shape of `SystemColorTracker.GarbageCollectList`.
- **StaticPrimitiveField:** a null static becomes `new int[3]`, then grows; the same length keeps the
  array's identity.
- **LocalInterfaceArray, LocalShrink:** `ref local` with interface and string elements, growing and
  shrinking (`ExecutionContext.SetLocalValue`).
- **GenericInstanceField, GenericPrimitiveField:** `ref this.Items` with `T = !0` closed over
  `string` and `long`.
- **ExactPrimitiveType, ExactReferenceType:** the resized array is `uint[]` / `IShape[]`, as on the
  CLR. On main, `ExactPrimitiveType` trapped in Edge because the resized array had no exact type.
- **StackOfStrings, StackOfInts:** CoreLib's own `Stack<T>.Grow` from System.Collections.
- **ConditionalSize:** `count == 0 ? 4 : count * 2` and `numbers == null ? 5 : …` sizes, the
  shape of `OidCollection.Add` and List-style growth.
- **NegativeSize:** `ArgumentOutOfRangeException` leaves the array unchanged.
- **OtherStaticInSize:** stays a located -2 at the call. The size reads another class's static field,
  whose type initializer could write the resized field.
- **StructElements:** stays a located -2 at the call, for an array of value-type aggregates.

All twelve compiled cases match the x86 CLR in Edge, and the two diagnostics are located at their
`Array.Resize` calls. With the main compiler, every new shape was -2 and `ExactPrimitiveType`
trapped at run time.
