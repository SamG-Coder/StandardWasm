# Stage 597 · Type descriptors as RuntimeType receivers

Run `npm run demo -- stage-597-descriptor-receivers` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

The WinForms trapping build (#232, decisions 0180 and 0196) stopped at a -1 (malformed) in CoreLib's
`Marshal.DestroyStructure` IL 0x48. That method checks `structureType is RuntimeType` and calls
`RuntimeType.GetUnderlyingNativeHandle` on the result. StandardWasm represents a `Type` as a
compiler-owned descriptor (`RuntimeTypeMetadata`), not as an instance of CoreLib's `RuntimeType`
class layout. `StackDepths.CallShape` therefore saw a descriptor where the class was expected and
reported that valid IL as malformed.

It is now a located -2 (unsupported), so a trapping build traps the method. The check runs before
assignability, so a descriptor parameter that accepts the descriptor is unaffected.

Cases, an ordinary netstandard2.0 library built as C# 7.3:
- **Arithmetic:** ordinary code in the same library matches the x86 CLR in Edge.
- **DestroyPoint:** `Marshal.DestroyStructure(memory, typeof(Point))` is a located -2 at CoreLib's
  `Marshal.DestroyStructure`, at the `GetUnderlyingNativeHandle` call (the oracle finds the row and
  IL offset by reflection). On main it was a -1 there.
