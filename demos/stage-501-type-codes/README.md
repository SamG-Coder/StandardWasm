# Stage 501 · Type codes

Run `npm run demo -- stage-501-type-codes` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

CoreLib's static `Type.GetTypeCode(Type)` reaches `RuntimeType.GetTypeCodeImpl` and
`Type.GetRuntimeTypeCode`, which read the element type through the runtime type handle.
`ConcurrentDictionary` calls it to decide whether a value write is atomic, which made it a WinForms blocker (#315).
A direct call now becomes the `RuntimeTypeCode` descriptor operation (record 479). Each descriptor's
`TypeCode` is fixed in a generated table when the program is linked:

- `DBNull` is 2, `Boolean` to `Double` are 3 to 14, `Decimal` is 15, `DateTime` is 16 and `String` is 18.
- An enum takes the code of its underlying integer type.
- Every other type is `Object` (1), including generic definitions, closed instantiations and arrays.
- `null` is `Empty` (0).

An enum over `char` or `bool`, an enum nested in a generic type, or a synthesized descriptor has no table
entry. The call traps rather than answer `Object`. The argument must be a runtime descriptor or `null`; any
other `Type` value is reported as -2.

Each case packs four codes as two digits each.

- **Primitives, Integers, Wides:** the twelve primitive types.
- **Specials:** `decimal`, `DateTime`, `string`, `DBNull`.
- **Enums:** enums over `byte`, `long`, `int` and `ushort`.
- **Objects:** `object`, a class, a struct, `int[]`.
- **Generics:** `List<int>`, `int?`, `List<>`, `System.Enum`.
- **ThroughVariable:** a null `Type` value, a static `Type` field, a `Type` parameter and a null parameter.
- **Literal:** `GetTypeCode(null)` and `Guid`.
- **Generic:** `typeof(T)` for `int` and `string`.
