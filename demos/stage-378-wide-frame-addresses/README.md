# Stage 378 · Addresses of int64 locals

Run `npm run demo -- stage-378-wide-frame-addresses` on Windows with the .NET 10 SDK, the x86
runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile
`BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

Taking the address of a local as an unmanaged pointer (`&value`, IL `ldloca; conv.u`) gives the
local one slot in linear memory for the whole frame. Every IL read and write of the local and every
pointer to it observe the same bytes. Native-int locals and explicit `int`/`uint` locals already used
a four-byte word. A `long` or `ulong` local got no slot, so the compiler returned -1 (malformed) on
valid IL (#342). That's the shape of kernel32's `QueryUnbiasedInterruptTime(ulong*)`. Such a local
now gets an eight-byte word, read with `i64.load` and written with `i64.store`.

The fixture is an ordinary .NET Standard 2.0 library. The x86 CLR runs it as the oracle, and Node
and Edge must return its value for every kernel:

- a `ulong` local filled through a pointer, the `QueryUnbiasedInterruptTime` shape
- the fourth of four `ulong` locals addressed while the others stay ordinary locals
- a `long` local updated through a pointer, then directly, then through the pointer again
- a pointer kept in a local while the local itself is incremented
- a block-scoped `ulong` addressed in each loop iteration

Main returned -1 for all five.
