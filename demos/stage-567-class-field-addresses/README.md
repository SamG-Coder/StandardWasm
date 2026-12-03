# Stage 567 · Init-only class field addresses in their constructor

Run `npm run demo -- stage-567-class-field-addresses` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

`SafeHandle`'s constructor ends with `Volatile.Write(ref _fullyInitialized, true)`, and
`_fullyInitialized` is a `readonly bool`. The WinForms census counts 46 methods blocked at that `ldflda`.
A class's `Int32`, `Int64`, `Boolean` and native-word fields already open as projected managed locations
(Stages 163 and 182). Init-only fields were kept out of that mutable path entirely. ECMA-335 II.16.1.2
allows an init-only field's address in an instance constructor of its own declaring type, so that case is
now admitted: a `.ctor` of the field's exact declaring TypeDef, through a FieldDef token in the same
assembly. An address taken anywhere else, including a derived class's constructor, stays diagnosed.

All three cases match the x86 CLR (10.0.10) in Edge 158:

- **ReadonlyFieldsInConstructor:** an abstract base's constructor writes readonly `bool`, `int` and `long`
  fields through `Volatile.Write`, a `ref int` helper and `Interlocked.Add`, reached through a derived
  constructor. It returns -2 on main.
- **BooleanFieldWrite, NumericFieldWrites:** the same accesses on ordinary fields, as regression cases.
