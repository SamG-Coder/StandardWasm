# Stage 560 · Span Clear

Run `npm run demo -- stage-560-span-clear` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime
and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Swarm G1 on #329 found one site that stopped 1,216 methods. CoreLib's
`SearchValues.TryGetSingleRange` clears a sliced `Span<bool>` (`ldloca.s 3; call Clear`).
[Decision 0182](../../docs/decisions/0182-span-clear.md) lowers `Span<T>.Clear()` for writable byte,
bool, char and int spans:
- an `array.fill` for an array-backed view;
- a `memory.fill` for a stackalloc (linear-memory) view;
- nothing for a default span.

Cases:
- **ClearStackBools, ClearArrayBools:** TryGetSingleRange's shape. A `stackalloc bool[256]` or a
  `new bool[300]` is filled, sliced, cleared and then partly marked again.
- **ClearIntSlice, ClearChars:** clearing a middle or tail slice zeroes exactly that range of the
  original array.
- **ClearStackInts:** a stackalloc `Span<int>` tail, cleared four bytes per element.
- **ClearDefault:** `default(Span<int>).Clear()` does nothing.
- **ClearArgument:** `Clear` on a span parameter (`ldarga.s`) writes through to the caller's array.

On main, each `Clear` call was a located -2 at its `ldloca`/`ldarga`. All seven cases now match the
x86 CLR in Edge.
