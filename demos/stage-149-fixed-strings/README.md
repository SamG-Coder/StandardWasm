# Stage 149 · Fixed strings

Run `npm run demo -- stage-149-fixed-strings` on Windows with the .NET 10 SDK, Node and
Microsoft Edge. Build the self-hosted compiler with `npm test` first.

`fixed (char* p = s)` takes the address of a string's UTF-16 code units. Linear memory cannot
address a Wasm GC string. The compiler therefore copies the code units and a NUL terminator
onto the frame's shadow stack (Stage 137), and `p` addresses that copy. A null string stays
address zero. An empty string gets a buffer holding a single NUL.

Roslyn emits a different pinning form for each target, so the same kernels are built twice:

- **netstandard2.0:** a `pinned string` local, `conv.u` and an addition of
  `RuntimeHelpers.OffsetToStringData`.
- **net10.0:** a `pinned char&` local filled by `string.GetPinnableReference()`.

The CLR runs both builds. Node and Edge must return the CLR's value for every case.

The kernels cover:

- the first code unit, a position-weighted sum and the guaranteed terminator
- a managed callee that scans the pointer to its NUL
- two strings pinned at once and compared
- a `stackalloc` buffer filled from a fixed string
- 40 pins in one loop, and 100,000 pins of a 300-unit string, which reuse one copy
- the same address for the same string pinned twice in one frame and across a call, as on
  the CLR, and distinct addresses for distinct strings with equal contents
- a `NullReferenceException` that leaves a fixed statement
- reads after the pointer is passed to a call

The strings are:

- null
- empty
- ASCII
- a CJK unit with a surrogate pair
- a leading NUL
- 300 code units built at run time

Fixing `&array[0]` remains a located diagnostic, at the pinned `stloc` since decision 0194 gave `ldelema char` a managed cell. Fixing a `char[]` compiles since decision 0105's
copy-based array pins, so `PinnedArray` now runs against the CLR for every selection: a null array, an
empty one (both pin to null), and arrays whose elements it reads and writes through the pointer and
reads back after the fixed block (#374). The design and its
limitations are in decision 0077.
