# Stage 377 · Nested struct fields through native addresses

Run `npm run demo -- stage-377-native-nested-fields` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

A static struct field that IL addresses (`ldsflda`) lives in linear memory, and its fields are read
and written through that native address (decision 0071, `p->F`). When the field `F` is itself a
struct, `plain.r.a` compiles to `ldsflda plain; ldflda r; ldfld a`. The compiler folds that into
`ldfld r; ldfld a`. Through a native address, `ldfld r` was emitted as a single `i32.load` at r's
offset, and the following `ldfld a` read an unrelated empty struct, so every nested field read 0
with no diagnostic (#356). A whole-struct store through the address (`plain.r = value`) produced an
invalid module.

A nested struct field with a native aggregate plan is now read and written whole at `p + offset`,
with one memory access per stored field, just as `ldobj`/`stobj` on a struct pointer do. A nested
struct field without a plan is a located -2, never a one-word access.

The fixture is an ordinary .NET Standard 2.0 library. The x86 CLR runs it as the oracle, and Node
and Edge must return its value for every kernel:

- the #356 copy (a local with nested writes stored to a static, read back through the static).
  Main returned 100 instead of 156.
- the same struct with a `fixed` buffer after the nested struct, the shape of `PAINTSTRUCT`.
  Main returned 100.
- a whole nested struct stored through the static's address. Main emitted an invalid module.
- a nested struct read whole through the static's address
- nested field writes through the address, plus instance-field and array-element copies (controls)
