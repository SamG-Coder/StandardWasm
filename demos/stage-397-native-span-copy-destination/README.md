# Stage 397 · Native span copy destination

Run `npm run demo -- stage-397-native-span-copy-destination` on Windows with the .NET 10 SDK, the
x86 .NET 10 runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The fixture is an ordinary net10.0 library bundled with `System.Runtime` and the x86 CoreLib (#288).
It copies a `ReadOnlySpan<char>` into `new Span<char>(pointer, length)` over `stackalloc` memory,
the shape CoreLib's `TextInfo.ToLowerAsciiInvariant` uses (and that `ResourceManager` reaches):

- **ConstantLength:** a constant length at the start of the buffer.
- **LocalLength:** a length from a local, at `pointer + 1`.
- **TooShort:** a destination shorter than the source raises `ArgumentException` and writes nothing.
- **Empty:** an empty copy leaves the buffer unchanged.

The compiler lowers the pattern to a read of the source descriptor, a native character view
(`NativeCharacterSpan`), and the existing character copy, which checks the destination's extent.
The pointer may carry a constant byte offset. Other pointer expressions keep their diagnostics.
