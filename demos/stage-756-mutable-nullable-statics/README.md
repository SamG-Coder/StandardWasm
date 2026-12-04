# Stage 756 · Mutable nullable statics

Run `npm run demo -- stage-756-mutable-nullable-statics` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

G4's startup trace of the unchanged WinForms app (#232) showed that `Application.get_ColorMode` runs at startup and
traps. Its body is `ldsflda s_colorMode; call Nullable<SystemColorMode>::GetValueOrDefault()`, a member called on the
address of a mutable static `Nullable<T>`. Only readonly value-type statics could be addressed as managed locations
(value cells), so this was a located -2.

A mutable `Nullable<T>` static now takes a value cell too. Once any method takes the field's address, every load and
store of the field goes through the cell. Discovering a new cell re-emits the pass, so earlier accesses agree. Other
mutable structs keep their existing paths, because a blittable static may be used through a pointer.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its
value for each kernel:
- **The default `ColorMode` and `HasValue`.**
- **Setting the field, reading it through `GetValueOrDefault`, `Value` and `HasValue`, then clearing it to null.**
- **A `Nullable<int>` counter** updated and read through its address.
