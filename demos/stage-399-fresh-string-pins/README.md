# Stage 399 · Fresh-string pins

Run `npm run demo -- stage-399-fresh-string-pins` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

The fixture is an ordinary net10.0 library bundled with `System.Runtime` and the x86 CoreLib
(decision 0111). Each case creates a string with `new string(char[])`, writes it through
`fixed (char* p = s)`, and hashes the result. This is the pattern CoreLib's formatters use with
`FastAllocateString`. The compiler copies the fresh string to native memory and writes the copy back
into the string's characters when the fixed block ends.

- **LoopWrites:** writes every character in a loop.
- **HelperWrites:** passes the pointer to a method that writes. Roslyn keeps this string on the
  evaluation stack, which exercises the stack shape.
- **LengthWhilePinned:** reads `s.Length` inside the fixed block.
- **NestedPins:** two fresh strings pinned together.
- **Empty:** an empty string, which is the shared `string.Empty`.
- **ReadAfterPin:** indexes the string after the fixed block.

All six results match the CLR.
