# Stage 462 · CoreLib read-only string pins

Run `npm run demo -- stage-462-corelib-readonly-string-pins` on Windows with the .NET 10 SDK, the x86
.NET 10 runtime, Node and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from
the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This stage compiles the CoreCLR x86 CoreLib's own `TextInfo.ToLowerAsciiInvariant(string)` (decision 0112, #273).
That method pins its argument with `fixed (char* pSource = s)` and only reads through the pointer.
It also pins a fresh `FastAllocateString` result and writes through that one (decision 0111). The
fixture's strings come from a separate ordinary C# module, as in Stage 304, which runs Mono's version
of the same method.

- **Nine inputs** match the CLR: empty, no capitals, range edges `@ABC[`, non-ASCII letters,
  supplementary and lone surrogates, a long mixed string, and null (`NullReferenceException`).
  Unchanged inputs return the same string object; changed ones return a fresh string.
- **The negative case** is `PathInternal.EqualStartingCharacterCount`. It pins two strings and then
  advances copies of the pointers, which the read-only proof does not accept, so it stays a located -2
  at a pin store.

The CoreLib module imports only linear memory, which holds the pin's shadow-stack copy.
