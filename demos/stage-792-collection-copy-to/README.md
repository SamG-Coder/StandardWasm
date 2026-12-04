# Stage 792 · `List<T>` ICollection.CopyTo in a module with rank-2 arrays

Run `npm run demo -- stage-792-collection-copy-to` on Windows with the .NET 10 SDK, the x86 runtime, Node and Microsoft
Edge.

`List<T>`'s explicit `ICollection.CopyTo(Array, int)` calls `Array.Copy(_items, 0, array, index, _size)` into an
`Array`-typed destination. Decision 0218 lowers that copy. It also diagnosed every `Array`-value operation as -2 in a
module that builds a rank-2 array, because decision 0105 stores `T[,]` in its element's vector. WinForms builds rank-2
arrays, so all 28 instantiations of `List<T>.ICollection.CopyTo` in the plain trapping build were method traps (#232
startup row #2652).

Rank-2 arrays exist only for the Int32 and Int64 vectors, so only `Array` values of those vectors are ambiguous.
`ArrayValueGuard` traps on exactly those values, and every other copy, Length and Rank is exact (the decision 0218
amendment).

[Fixture](Fixture/Kernels.cs) kernels compare with the x86 CLR in Node and Edge:
- `string` → `string[]` and `object[]` (covariant);
- `Shape` → `IShape[]`, `Square` → `Shape[]`, and `IShape` → `Shape[]` (a downcast copy);
- a mismatched element type, which `List<T>` turns into ArgumentException;
- a destination too small (ArgumentException);
- the same copies in a module that builds a rank-2 `int[,]`.

`RejectIntsToInts` stays a located -2. A primitive source vector can't be told from its packed siblings (`int[]`
from `uint[]`), as decision 0218 already says.
