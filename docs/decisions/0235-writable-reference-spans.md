# 0235 · Reference-element spans (read-only and writable) and CoreLib's introsort over reference arrays

Status: agreed in #232 between swarm G4 and swarm G1 (Claude; G1 reviewed and approved c5edc740), at the coordinator's request. It
generalizes decision 0213 (`ReadOnlySpan<string>`) to every reference element type and adds writable spans. Nothing is
implemented yet. G1 implements the read-only half and G4 the writable half and the sort, once a run shows that startup
needs them (registration of `ReadOnlySpan<T>.op_Implicit(T[])` for about 10 element types does not prove execution).

## Problem

`Array.Sort` and `List<T>.Sort` over reference elements (`string[]`, an array of a class, with `IComparer<T>`,
`Comparison<T>` or `IComparable<T>` items) are located -2:

- `Array.Sort<T>(T[])` [CoreLib 740] stops at IL 0x1D, and `Array.Sort<T>(T[], int, int, IComparer<T>)` [746] at IL 0x40.
- Both build `new Span<T>(ref MemoryMarshal.GetArrayDataReference(array) [+ index], length)` and pass it to
  `ArraySortHelper<T>.Default.Sort(Span<T>, IComparer<T>)`.

The only reference-element spans are read-only:
- `ReadOnlySpan<object>` (decision 0069);
- `ReadOnlySpan<string>` (decision 0213, `ReferenceSpan(String)`).

Sorting needs a writable `Span<T>`, element access by `ref T` (swaps, pivot partitioning), `Slice`, and the address
arithmetic `GenericArraySortHelper<T>` does with `Unsafe.Add` and `Unsafe.IsAddressLessThan`.

`Array.Sort` over primitive elements already works (`Array.Sort(int[])` matches the CLR). The startup rows #1305 and
#1309 that named this sort were `Array.Sort<int>`/`<ulong>` inside EventSource's `ManifestBuilder`, which decision 0226
keeps unreached. That is why this stays a proposal until a run shows a reference sort on the path.

## Why not a substitute sort

The CLR's introsort is not stable. Equal keys under a comparer (two `Item`s with the same key, case-insensitive
strings) end in an order that depends on the exact pivot, partition and heap-sort steps. A different algorithm, even a
correct one, would change observable results, so the sort must run CoreLib's own `ArraySortHelper<T>` and
`GenericArraySortHelper<T>` bodies.

## Rule

### Reference-element spans

`Span<T>` and `ReadOnlySpan<T>` of a reference type `T` (String or a class or interface layout) keep `T` in the
verifier.

- **Codes.** Read-only spans are `0x80000 + T` and writable spans `0x90000 + T`. Both lie below `EnumKeyBase`
  (0x100000) and clear of the 16-bit-range tags (`SimdVectors` 63800/64000, `WideTuples` 64200).
  - `SignatureTypes.IsValueLocation` stays `type >= 65536` except for these codes:
    `type >= 65536 && !IsReferenceSpanCode(type)`. Value locations legitimately live far above 65536: class value
    locations end at 65536 + FirstClass + MaxClasses = 81560, and an enum key's value location is
    `65536 + key >= 0x110000`. Neither range meets `[0x80000, 0xA0000)`.
  - `LocatedValue` is only reached behind `IsValueLocation`. The 53 `IsValueLocation` call sites keep their meaning.
  - `ReferenceSpan(String)` keeps its current code (32048) as an alias of the read-only `String` span, so decision
    0213's fixtures (`MemoryExtensions.Split`, `String.JoinCore`) are untouched.
  - The range above the reference locations (48792) was ruled out: it holds only about 15000 keys before the
    `SimdVectors` tags, and class ids need 16024.
- **Descriptor.** Every span's `(owner, start, length)`. The owner is `T[]`'s registered vector, which decision 0195
  makes exactly `T[]`.
- **Exact owners.** One owner type per `T` keeps element reads cast-free.
  - **Writable.** `new Span<T>(T[])` keeps the CLR's covariance check: the owner is `ref.test`ed against `T[]`'s exact
    Wasm array type, and a covariant `Derived[]` throws `ArrayTypeMismatchException` (a tagged throw, decision 0054), as
    on the CLR.
  - **Read-only.** `new ReadOnlySpan<T>(T[])` has no such check on the CLR, so a `ReadOnlySpan<Base>` over a `Derived[]`
    is legal there. Here the same `ref.test` makes that case a located trap. It is diagnosed, never cast per element,
    and is widened only if a real path needs it.
  - A null array gives the default span, as on the CLR.
- **From an array.** `new Span<T>(T[])`, `new Span<T>(T[], int, int)`, `op_Implicit(T[])` and their `ReadOnlySpan<T>`
  forms take the whole-array view and slice it with the CLR's range checks. They reuse decision 0211's
  `ValueArrayAsSpan`/`ValueArrayRangeSpan` records with the reference-span operand.
- **CoreLib's array-data form.** `new Span<T>(ref Unsafe.Add(ref GetArrayDataReference(array), index), length)`, as in
  `Array.Sort` and `List<T>.Sort`, is fused to `new Span<T>(array, index, length)`:
  - The fusion applies only after the method's own argument checks, where `index` and `length` are already proven in
    range. `GetArrayDataReference` has no other use in the fused sequence.
  - Any other use of `GetArrayDataReference<T>` for a reference `T` stays -2.

### Element locations

`span[i]` (`get_Item`, returning `ref T`; `ref readonly T` for read-only spans) gives decision 0042's `(owner, index)`
location over the owner array, at `start + i`, after the CLR's `(uint)i < (uint)Length` check
(IndexOutOfRangeException). Decision 0213's read-only `SpanRead` fusion (`get_Item` then `ldind.ref`) stays the fast path
for reads.

- **Location type.** `T`'s reference location (`ReferenceLocationBase + T`, or `StringLocation`/`ObjectLocation`), the
  same location `ldelema` gives for that array. `ldobj`/`stobj`/`ldind.ref`/`stind.ref` through it read and write the
  array element itself.
- **`Unsafe.Add<T>(ref T, int|nint)`.** Moves the index of a location whose owner is a reference array. A result outside
  `0..array.Length` traps, where the CLR's behaviour is undefined.
- **`Unsafe.IsAddressLessThan` / `IsAddressGreaterThan` / `AreSame`.** For two locations with the same owner these
  compare indices. Different owners are a located -2: CoreLib's sort only compares positions inside one span.
- **`Slice`, `Length`, `IsEmpty`.** Read the descriptor, as for the other spans.

### The sort helpers

- **`ArraySortHelper<T>.CreateArraySortHelper()`** (row #1309) chooses by reflection:
  `typeof(IComparable<T>).IsAssignableFrom(typeof(T))` picks `GenericArraySortHelper<T>` through
  `RuntimeTypeHandle.CreateInstanceForAnotherGenericParameter`, otherwise `ArraySortHelper<T>`.
  - For a closed `T` the answer is fixed. The body is replaced by `newobj` of the chosen class, decided from the
    bundle's interface map with the same rule as `IsAssignableFrom`: exact implementation, or variance through
    `IComparable<in T>`.
  - An unresolvable `T` stays -2.
- **The rest compiles as written.** That covers `IntrospectiveSort`, `IntroSort`, `PickPivotAndPartition`,
  `InsertionSort`, `HeapSort`/`DownHeap` and the generic `SwapIfGreater`/`LessThan`/`GreaterThan`.
  - Comparisons are the existing calls: a `Comparison<T>` delegate (`comparer.Compare`) or the constrained
    `CompareTo(T)` (interface dispatch, with String's arm from Stage 784).
  - `typeof(T) == typeof(double)` guards fold as closed type tests (`RuntimeTypeBranches`).

## Why it's exact

- The span and its element locations address the array itself, so every swap is visible in the array at once, as on the
  CLR, including when a comparer throws partway through.
- The algorithm is CoreLib's, step for step.
- Covariance and range checks are the CLR's.
- Anything outside these shapes is a located -2, never a guess.

## Fixture (when implemented)

A stage compares the x86 CLR with Node and Edge on:
- `Array.Sort(string[])`, with the default and an ordinal comparer;
- an array of an `IComparable<T>` class with duplicate keys, where instability is observable;
- `Array.Sort(T[], IComparer<T>)` and `Array.Sort(T[], Comparison<T>)`;
- `Array.Sort` with an index and a length;
- `List<T>.Sort()`;
- a comparer that throws midway, so the partially sorted array is observable;
- a covariant `Derived[]` sorted as `Base[]` (ArrayTypeMismatchException on both);
- a read-only span over `string[]` and over a class array, read and sliced.

## Not covered

- Sorting with a separate items array (`Array.Sort(keys, items)`).
- `MemoryExtensions.Sort(Span<T>)` over spans that don't come from an array.
- Value-type element sorting beyond today's primitive support (decision 0211's value spans would take the same route).
