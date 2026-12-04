# Stage 797 · SharedArrayPool's array hash and element CompareExchange

Run `npm run demo -- stage-797-array-root-virtuals` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

`DefaultInterpolatedStringHandler` rents its buffer from `ArrayPool<char>.Shared`. `SystemEvents.Initialize` builds its
window class name that way at startup (Stage 757). Three `SharedArrayPool<T>` methods were method traps (#232 rows
#1141 and #1153):

- **`Rent` @72 and `Return` @162** log `buffer.GetHashCode()`, a `callvirt Object::GetHashCode` on a `T[]`. A virtual
  root call on an array receiver was diagnosed. No array type overrides Object's `ToString`, `Equals` or
  `GetHashCode`, so the call now binds Object's own body directly, for every vector (primitive or registered).
- **`CreatePerCorePartitions` @20** is `Interlocked.CompareExchange(ref _buckets[i], inst, null) ?? inst`. A class
  element's address can't be passed to a call (decision 0158). The straight-line form
  `ldelema T; load; load; call Interlocked.CompareExchange<T>` for a reference T is now one record
  (`ElementCompareExchange`), from either CoreLib's MethodDef or a MemberRef through `System.Threading`. It:
  - runs ldelema's null and bounds checks;
  - reads the element and compares it with the comparand by reference;
  - stores the value on a match and returns the old element.

  That is the atomic exchange on single-threaded Wasm.

[Fixture](Fixture/Kernels.cs) kernels compare with the x86 CLR in Node and Edge, as a trapping build whose runs must
not fire a trap:
- `GetHashCode` on `char[]` and `string[]` (direct and through `T[]`);
- `Equals` on `int[]`;
- `Interlocked.CompareExchange` on a class-array element (hit, miss, out of range) and on an `object[]` element.

**Stage 757** gets past `SharedArrayPool<char>.Rent` with this change. Its next stop is `EventSource.Initialize` in
`ArrayPoolEventSource`'s static constructor, lane G's row. `SharedArrayPool<T>.Trim` @217 still traps; it runs from
a GC callback, not at startup.
