# Stage 590 · Receiver stores, char element addresses and Array casts

Run `npm run demo -- stage-590-casts-and-value-stores` on Windows with the .NET 10 SDK, the x86
.NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from
the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

Swarm G7 (#329) handles census sites for casts and value construction.
[Decision 0194](../../docs/decisions/0194-receiver-stores-element-cells-and-array-casts.md) covers
three shapes:

- **`this = value` in a struct constructor** (`ldarg.0; ...; stobj S`, as in `Guid::.ctor`)
  replaces decision 0042's receiver aggregate.
- **`ldelema char` / `ldelema uint16`** gives a `CharacterLocation` cell over the `Chars` vector.
- **`isinst`/`castclass System.Array`** is now a located -2. Before, it compiled to a heap test
  that every array failed.

Cases (an ordinary C# library, compared with the x86 CLR):
- **WholeValueConstructorStore:** a struct constructor that assigns `this` from a call, from
  `new`, and conditionally from `default`.
- **WholeValueThenField:** `this = from; Count += extra;`. The field update sees the
  replaced receiver.
- **CharElementAddress, UInt16ElementAddress:** write and read through `ref values[i]`, including
  a `ushort` above 32767 (zero extension).
- **CastToClosedGeneric:** `castclass List<string>` from `object`.
- **ArrayClassTests:** `o is Array` over arrays and non-arrays. Expected: a located -2 at the cast
  (IL 0x10).

On main 9c072912 the first four cases were -2. `ArrayClassTests` compiled and returned 0 instead
of 400030. With this change every compiled case matches the x86 CLR in Edge.
