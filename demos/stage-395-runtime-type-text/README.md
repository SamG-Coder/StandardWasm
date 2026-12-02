# Stage 395 · Runtime type text

Run `npm run demo -- stage-395-runtime-type-text` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The fixture is an ordinary net10.0 library, bundled as the library, `System.Runtime` and the x86
CoreLib (#288, decision 0110). It covers:

- **`Type.FullName` on descriptors:** a primitive, a doubly nested type (`Outer+Inner+Deeper`),
  arrays of a primitive and of a nested type, and the length of a top-level name.
- **Reads through a `System.Type`-typed value:** a static field returned by a method holds a
  descriptor (Stage 368). `FullName`, `Name`, `Namespace` and `Assembly` give the CLR's results.
- **Null receiver:** reading `Name` through a null `Type` raises `NullReferenceException`.

`FullName` of a closed generic type uses assembly-qualified arguments, which is not implemented.
A program that reads `FullName` while any closed generic descriptor exists gets a located -2 at its
first `FullName` read. A descriptor read through a `Type`-typed value is a located -2 if the program
also allocates a `Type`, `MemberInfo` or `Module` subclass, because that value might not be a
descriptor.
