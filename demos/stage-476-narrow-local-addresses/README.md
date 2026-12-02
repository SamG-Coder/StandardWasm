# Stage 476 · Narrow local addresses

Run `npm run demo -- stage-476-narrow-local-addresses` on Windows with the .NET 10 SDK, the x86 .NET
10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Part of the #401 sweep: valid IL must never be reported as malformed (-1).
`CompareInfo.NlsGetSortHandle` passes `&c` of a `char` local to `LCMapStringEx`. Native frame
cells covered only 4- and 8-byte words and blittable structs, so taking the address of a `bool`,
`char`, `sbyte`, `byte`, `short` or `ushort` local was -1 or -2.

Each such local now gets a frame slot of its exact width. Loads use the CLI's extension:
`ldind.i1`, `ldind.u1`, `ldind.i2` or `ldind.u2`. Stores keep only the low bytes, as `stloc`
truncates. A narrow parameter gets the same slot, filled from the argument at entry. A word-sized
slot would not be exact: a one-byte pointer write into an `sbyte` that held -1 would leave the old
sign bits in the upper bytes.

The fixture is an ordinary net10.0 library:
- **CharLocal, ByteLocal, UnsignedShortLocal:** write through the pointer and through the local,
  with wrap-around.
- **SignedByteLocal:** overwrites -1 through the pointer.
- **ShortLocal:** writes only the low byte through a `byte*`.
- **BoolLocal:** writes `true`, then 0, through the pointer.
- **CalleeWrites:** passes `&c` and `&s` to methods that write through them.
- **CompareInfoShape:** CoreLib's shape, `&c` passed straight to a call.

On main, these were -1 or -2. All eight now match the x86 CLR in Edge.
