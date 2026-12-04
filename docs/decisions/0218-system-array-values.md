# 0218 · `System.Array`-typed values

Status: proposed (#329, #232). Claude (swarm G4) wrote it on 2026-12-04 for the WinForms-compiles
milestone. It extends decision 0105 (rank-2 arrays) and the `Array.Copy` lowering (`ArrayCopyWasm`).

## Problem

A value whose static type is `System.Array` couldn't hold an array. CoreLib's `Array` class registered as an
ordinary class layout, which is a Wasm struct heap, while every CLI vector is a Wasm GC array. So passing an
array to an `Array` parameter was a -2 at the call, even for a direct call.

WinForms reaches this on the startup path of every form:
- `Control.CreateControl` (System.Windows.Forms 3442, IL 0x46) copies its children with
  `ArrangedElementCollection.CopyTo(Array, int)`.
- That calls `((ICollection)List<IArrangedElement>).CopyTo(Array, int)`, CoreLib's `List<T>` explicit
  implementation (CoreLib 42087), which does three things:
  - `array.Rank != 1` → ArgumentException;
  - `Array.Copy(_items, 0, array, index, _size)` inside `catch (ArrayTypeMismatchException)`;
  - that copy is from `IArrangedElement[]` into a fresh `Control[]`, so each element is cast.

Lane G's discovery list has the same shape elsewhere (`ImageCollection.GetEnumerator` → `Array.GetEnumerator`,
other `ICollection.CopyTo(Array, int)`).

## Decision

**Representation.** CoreLib's `System.Array` layout is tagged when it registers. A value of that static type is
represented as `eqref`, as interface values are (`ObjectLayouts.Representation`). Every vector is assignable to
it. `isinst` and `castclass System.Array` keep their existing located -2.

The representation is the same wherever the static type appears: parameters, locals, instance and static fields,
struct fields and returns. So CoreLib's `SharedArrayPool<T>` can keep a `T[]` in its `Array`-typed
`SharedArrayPoolThreadLocalArray.Array` field (`Return`, CoreLib 14890 IL 0x62, swarm G1b) and read it back.

*Alternative considered (G1b): the abstract `arrayref`.* Every vector also upcasts to `(ref null array)`, and
`Length` would then need no cast. It would need its own storage key through the type section, locals, fields and
the call ABI, for one `ref.cast` saved per `Length`. `eqref` reuses the interface-value path that every one of
those already handles, so this decision keeps `eqref`. `isinst` and `castclass` against `T[]` from an `Array`
value use the existing vector cast rules either way.

**`Unsafe.As<T>(object)` with a reference `T`** is how `SharedArrayPool<T>.Rent` reads the slot back. It now
re-types the reference (`ReferenceCastWasm.Reinterpret`), whether a CoreLib MethodDef or a user MemberRef names
it. The CLR performs no check, so the lowering performs no CLI test either. It casts to `T`'s Wasm representation
with `ref.cast null`, and does nothing for an `eqref` one.
- A valid use is exact, including `byte[]` and `bool[]`, which share a vector.
- An object that isn't a `T`, which the CLR would silently mistype, traps.
- Delegate, `EventArgs`, Type-descriptor and value-type targets keep CoreLib's body.

**Members on an `Array` value** (`ArrayValues`, a `CoreLibCallLowering` rule): a `call` or `callvirt` of CoreLib's
`int32 Array::get_Length()` or `get_Rank()` becomes an `ArrayLength` record. It may be a user MemberRef or
CoreLib's own MethodDef, as in `List<T>`'s `ICollection.CopyTo`. The receiver is null-checked first, as `callvirt`
requires.
- `Length` casts to `arrayref` and reads `array.len`, the actual vector's length.
- `Rank` is 1 for a vector.
- Other members keep their CoreLib bodies or their existing diagnoses.

**`Array.Copy` into an `Array`-typed destination** (`ArrayCopyInto`), from a source that is statically a vector
`S` of reference elements. Each call site calls a helper generated per `S` once the module's layouts are final,
`(S, int32, eqref, int32, int32) -> void`.
- **Checks, in CoreCLR `CopyImpl`'s order**, reported with decision 0054's fixed tags as the same-type copy does:
  1. null source, then null destination (ArgumentNull);
  2. negative length, then negative source and destination indices (ArgumentOutOfRange);
  3. the source range, then the destination range against each actual vector's length (Argument).
- **Then one arm per registered reference-element vector `V`**, chosen by `ref.test` on the destination. The test
  is exact, because Wasm array types with distinct element types are distinct.
  - **`V == S`:** `array.copy`, which handles a source equal to its destination.
  - **`S`'s element assignable to `V`'s:** an element loop that stores each element cast to `V`'s element
    representation.
  - **`V`'s element an exactly testable class** (a class layout or `String`, so `ref.test` is the CLR cast), and
    either derived from `S`'s element or `S`'s element is an interface or `Object`: an element loop. The first
    non-null element that fails `ref.test` raises InvalidCast, after the earlier stores, as CoreCLR's
    `CopyImplSlow` does.
  - **Both elements exactly testable classes, neither assignable:** CoreLib's own
    `ThrowHelper.ThrowArrayTypeMismatchException`. It is bound when a method reaches such a copy, so a managed
    `catch (ArrayTypeMismatchException)` sees the real object, and `List<T>` turns it into ArgumentException as
    the CLR does.
  - **Every other destination traps (`unreachable`) instead of copying:** an interface downcast, or value-type,
    primitive, boxing, unboxing or widening element relations. The CLR performs these, so they are not covered
    yet, and are never approximated.
- **A primitive source vector is a located -2 at the copy.** Packed heaps erase CLI element distinctions (bool/byte,
  int/uint), so `ref.test` couldn't decide CoreCLR's compatibility. An `Array`-typed source is also a located -2.

**Rank-2 arrays.** Decision 0105 stores a `T[,]` in its element's vector behind a two-element header, so neither
`array.len` nor a vector arm can tell it from a `T[]`. A bundle compile flags any rank-2 array creation or
access (`BundleImages.RankTwoArrays`), and the first `Array`-value operation is recorded
(`RuntimeReflectionPlan.ArrayValueRead`). A module with both is a located -2 at that operation. Ranks above 2 and
non-zero lower bounds were already diagnosed by decision 0105.

## Verification

Stage 682 compares an ordinary C# library on the x86 CLR and in Edge (10 results). It covers:
- `Array` parameters, with `Length` and `Rank`;
- the `CreateControl` shape: an interface-element `List<T>` copied into a class-element array through
  `ICollection.CopyTo`;
- a downcast that fails at a middle element;
- ArrayTypeMismatch caught directly, and as `List<T>`'s ArgumentException;
- upcasts into `object[]` and an interface array;
- an overlapping same-array copy;
- the range and null checks;
- `Array` locals over primitive and reference vectors;
- `SharedArrayPool<T>`'s store into an `Array` struct field and its `Unsafe.As<T[]>` load, over a class and `int`.

A primitive source and an `Array.Length` in a module with a rank-2 array are diagnosed -2 at their exact IL offsets.

## Amendment: only the rank-2 vectors are ambiguous (lane A, Stage 792)

**Problem.** The module-wide -2 made every `Array`-value operation in WinForms a trap, because WinForms builds rank-2
arrays. In the plain WinForms trapping build, all 28 instantiations of `List<T>.ICollection.CopyTo` became method
traps (#232 startup row #2652), reference-element ones included.

**Decision.** Decision 0105 builds rank-2 arrays only of `int`/`uint` (the Ints vector) and `long`/`ulong` (Longs).
`BundleImages.MarkRankTwo` records which of those two vectors the module's bodies create or read rank-2 arrays in,
and only `Array` values of exactly those vectors are ambiguous.
- `Array.Length` and `Array.Rank` call the module's one `ArrayValueGuard` helper after the null check. The helper is
  written at module end, once the rank-2 vectors are known. It is empty without rank-2 arrays. Otherwise it is
  `ref.test` against each recorded vector and `unreachable` on a match.
- The per-source `Array.Copy` helper runs the same tests on the destination, right after the null checks, where
  CoreCLR checks rank.
- The source of such a copy is a reference-element vector, which is never a rank-2 array.

An ambiguous value therefore stops at an explicit trap, and is never read as a longer vector. A one-dimensional
`int[]` or `long[]` seen as `Array` in such a module traps too, although the CLR would read it, so this is a trap and
not an approximation. Every other vector is exact.

**Evidence.**
- Stage 792 compares nine `List<T>.ICollection.CopyTo` kernels with the x86 CLR in Node and Edge, including one in a
  module that builds a rank-2 `int[,]`. A primitive source stays a located -2.
- Stage 682's `WithRankTwoArray` (formerly a `Reject` kernel) now matches the CLR.
