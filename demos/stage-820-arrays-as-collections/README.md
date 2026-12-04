# Stage 820 · Arrays as generic collections

Run `npm run demo -- stage-820-arrays-as-collections` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft
Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at it.

An SZ array `T[]` implements `IList<T>`, `ICollection<T>`, `IReadOnlyList<T>`, `IReadOnlyCollection<T>` and
`IEnumerable<T>`. The runtime supplies the members through `SZArrayHelper`. C# converts `T[]` to those interfaces without
a cast, and `ReadOnlyCollection<T>` (`Array.AsReadOnly`) and `List<T>(IEnumerable<T>)` call them on arrays. Before this
stage, only an exact class-element array as `IEnumerable<T>` worked. A direct call stopped at the call site, `int[]` or
`string[]` at an interface site reached `unreachable`, and `string[] is ICollection<string>` trapped.

This stage builds on compiler-structure's work in progress (b1e59e51): `isinst ICollection<T>`/`IList<T>` with array arms,
and SZArrayHelper members for exact class arrays.

- **`SzArrayEnumeration.IsArrayInterface`.** An array implements one of those interfaces with exactly its own element when
  the array is one of these:
  - a primitive vector whose storage the argument maps to (int and uint share Ints, decision 0105);
  - `string[]`;
  - a reference-class array.

  Value-type and enum elements, and covariance (`string[]` as `IEnumerable<object>`), stay a located -2.
- **Verification.** `Assignable` accepts such an array where the interface is expected.
- **Direct calls.** A call on a receiver that is statically an exact array binds SZArrayHelper's member, with T taken from
  the interface. An exact array is a primitive vector, `string[]`, or a sealed class's array; an `Animal[]` may hold a
  `Dog[]`.
- **Dispatch.** Interface sites get an arm for each allocated primitive array whose element the interface takes. The arm
  tests the exact per-element Wasm array type (`PrimitiveArrayWasm`). `string[]` and class arrays get arms through the
  existing class loop.
- **`isinst`.** The `ICollection<T>`/`IList<T>` test matches `string[]` too.

The kernels compile with run-time traps (decision 0180). Node and Edge must return the x86 CLR's 18 results:

- `Count`, the indexer get and set, `IndexOf`, `Contains`, `CopyTo`, `IsReadOnly`, and `Add` throwing
  NotSupportedException;
- `IReadOnlyList<int>`, and `foreach` over `IEnumerable<int>` and `IEnumerable<string>`;
- `ReadOnlyCollection<T>` over a sealed class's array, and `Array.AsReadOnly` over `string[]` and `int[]`;
- `List<T>` built from `int[]` and `string[]`;
- `object is ICollection<string>`.

The same runner fails on the compiler before this change.

Not covered here:

- `ICollection<int>.Contains` over `int[]`. SZArrayHelper.Contains calls `Array.IndexOf<int>`, which throws even when
  called directly (`Array.IndexOf(new[] { 4, 5, 6 }, 6)`). Its `sizeof(T)` branches and the packed-span helpers leave
  `Unsafe.As<int, byte|short|long>` placeholders unfolded. That is the separate `Array.IndexOf` row.
- Value-type and enum arrays as collections, array covariance, and the non-generic `IList`/`ICollection` on arrays.
