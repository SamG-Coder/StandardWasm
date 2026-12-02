# Stage 433 · Tracing type layouts

Run `npm run demo -- stage-433-tracing-type-layouts` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

The WinForms app's `Lock.TryEnterSlow` reads `NativeRuntimeEventSource.Log`. Binding that static
field lays out `EventSource` and every type its fields reach. Three CoreLib shapes in that closure
were rejected. Decision 0137 admits them:

- **`EventDescriptor`**: `[StructLayout(Explicit, Size = 16)]`, with overlapping fields that
  already cover the 16 bytes. A declared size that adds no bytes beyond the fields' aligned extent
  is accepted.
- **`PropertyValue.Scalar`**: a union at offset 0 of bool, integers, floats, native integers and
  16-byte structs. Members with no slot projection (bool, native integers, nested structs) are
  *unrepresented*. Any access to one is a located -2. The other members share their slot.
- **`NameInfo : ConcurrentSetItem<K, NameInfo>`**: a class that names itself in its base. The
  base is reserved with a placeholder argument, which becomes the class's ID once the class is
  reserved. The base's class-type constraint `where T : ConcurrentSetItem<K, T>` is checked by
  derivation. A generic `Node<T> : Item<T, Node<T>>` works the same way.

`box !T` on a closed reference `T` now keeps the type `T`, so `box !T; callvirt Base::M` under a
class constraint verifies.

The fixture is an ordinary .NET Standard 2.0 library. The x86 CLR runs it as the oracle. Node and
Edge must return its value for each kernel:

- descriptor field overlaps, keywords and copies
- Scalar narrow views, double bits, defaults, and a `Func<object, PropertyValue>` factory
- CRTP lookups through `ItemSet<string, NameItem>`, with the base named first
- a generic CRTP class
- a class constraint (`Kennel<T> where T : Animal`)
- a disjoint explicit layout with a larger declared size (decision 0105)

`RejectScalarGuid`, `RejectScalarBoolean`, `RejectScalarDecimal`, `RejectScalarIntPtr` and
`RejectScalarBytes` (a `byte*` view of the union) must be diagnosed (-2).
