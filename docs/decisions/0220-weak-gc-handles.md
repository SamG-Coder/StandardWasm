# 0220 · Weak GC handles

Status: accepted (lane A, #329, WinForms-runs milestone #617)

## Context

The WinForms Edge run ended with `NotSupportedException` from `GCHandle.InternalAlloc`. Lane G traced it
(#232) to `WeakReference<T>.Create` ← `Control..ctor`: every control creates a weak reference. The handle table
(`GcHandleWasm`, an instance-local traced table of [target, occupancy] pairs) accepted only `GCHandleType.Normal`.

## Decision

`InternalAlloc` accepts `Weak`, `WeakTrackResurrection` and `Normal`. The occupancy marker becomes `i31(type + 1)`.

- **Between collections a weak entry holds its target**, as a CLR handle does while no GC has run. `Target`,
  `TryGetTarget` and `SetTarget` read and write the entry exactly as for a normal handle.
- **Collections follow the CLR's order.** In a module that reaches `GC.Collect` or `GC.WaitForPendingFinalizers`
  (finalizer tracking, decision 0104), a collection runs `FinalizerQueueWasm.Discover`:
  - Normal (and Pinned) entries seed the mark. Weak entries do not (`ReachabilityWasm.SeedStrongHandles`).
  - After the mark, a `Weak` entry whose target is unmarked loses its target, before finalization is considered.
  - Unreachable finalizable objects move to the pending queue, as before.
  - A second mark, now seeded from the pending receivers, finds what finalization resurrects. A
    `WeakTrackResurrection` entry loses its target only if it is still unmarked. A long weak reference therefore keeps
    an object until its finalizer has run and a later collection finds it dead, as on the CLR.
- **Modules without finalizer tracking never collect.** Neither `GC.Collect` nor `WaitForPendingFinalizers` is
  reachable, so there is no point at which the CLR would have to have cleared a weak target. Holding it is a valid
  execution.
- **Tokens are multiples of four:** `(slot + 2) * 2`, like a pointer-aligned CLR handle. `WeakReference` tags its
  handle's two low bits (`TracksResurrectionBit` and `ComAwareBit`) and masks them off again, so a token with either
  bit set is not a handle (`InvalidOperationException`, as before).
- **Pinned stays unsupported.** `GCHandle.Alloc(…, Pinned)` and `set_Target` on a pinned handle keep throwing
  `NotSupportedException` at their pinnability check (`GcHandleBinding.RestrictPinned`). A pinned handle exists to
  give out `AddrOfPinnedObject`, a stable native address, and a Wasm GC object has none.

## Memory cost

A weak entry keeps its target alive in the engine's collector until a managed collection clears it, or until the
handle is freed (`WeakReference`'s finalizer frees it, and that finalizer runs only with tracking). In a module
without tracking, a weakly referenced object is therefore retained as long as its handle exists. For WinForms that is
one `Control` per `WeakReference<Control>`, which the control already outlives in practice. Freed handles never
reuse their pair (the table only grows), as for normal handles.

## Evidence

Stage 758 compares six kernels with the x86 CLR in Node and Edge:
- `WeakReference<T>` create, `TryGetTarget` and `SetTarget`;
- `GCHandle` Weak, WeakTrackResurrection and Normal `Alloc`, `Target`, `set_Target`, `Free` and `IsAllocated`;
- a weak-only target cleared by `GC.Collect`;
- a weak target held across `GC.Collect` by a strong reference;
- a finalizable target: a short and a long `WeakReference` across collect, finalize and collect again.

## Amendment: dependent handles and TryGetHashCode (lane A, Stage 799)

`ConditionalWeakTable<TKey, TValue>` stores each entry in a `System.Runtime.DependentHandle`, the CLR's ephemeron: the
dependent stays alive exactly while the target does. `SharedArrayPool<T>` keeps its per-thread buckets in one, and
WinForms keeps per-object state in others. The table also looks keys up with `RuntimeHelpers.TryGetHashCode`.

- **Handles.** A dependent handle takes two consecutive pairs of this table: `[target, i31(5)]` and
  `[dependent, i31(6)]`. Its token is the first pair's, `(slot + 2) * 2`.
  - `DependentHandles` binds CoreLib's primitives to it: `InternalAlloc` (and its GC-transition variant),
    `InternalGetTarget`, `InternalGetDependent`, `InternalGetTargetAndDependent` (whose `out` dependent is written
    through the location), `InternalSetDependent`, `InternalSetTargetToNull` and `InternalFree`.
  - A token that names no live dependent handle raises InvalidOperationException, as GCHandle's do.
  - `SeedStrongHandles` now seeds markers 3–4 only (Normal, Pinned).
- **Collections (ephemerons).** `ReachabilityWasm.Walk` reruns its worklist while a scan marks the dependent of every
  dependent handle whose target is marked, until nothing new is marked.
  - Both of `Discover`'s marks do this, so dependents of live targets, and of targets that finalization resurrects,
    survive, as CoreCLR's dependent-handle scans promote a secondary only through its primary.
  - After the second mark, a dependent handle whose target is still unmarked loses its target and its dependent. That
    is the phase in which CoreCLR clears dependent handles, with the resurrection-tracking weak handles.
- **`TryGetHashCode`.** CoreLib's `RuntimeHelpers.TryGetHashCode(object)` returns the hash code already stored for an
  object, or 0, and never assigns one. It becomes `standardwasm:runtime` / `identityHashPeek`, which reads decision
  0162's identity table without adding an entry (0 for null or for an object never hashed).

Evidence (Stage 799, x86 CLR, Node and Edge):
- Add, TryGetValue (a key never hashed is absent), Remove, AddOrUpdate, a duplicate Add (ArgumentException), and a key
  hashed before insertion.
- An ephemeron kernel across `GC.Collect` / `WaitForPendingFinalizers` / `GC.Collect`: the value of a kept key
  survives, and the value of a dropped key dies.
