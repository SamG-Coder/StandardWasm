# Stage 799 · ConditionalWeakTable: dependent handles and TryGetHashCode

Run `npm run demo -- stage-799-conditional-weak-table` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

`SharedArrayPool<T>.Return` registers its per-thread buckets in a `ConditionalWeakTable`
(`InitializeTlsBucketsAndTrimming`), and WinForms keeps per-object state in such tables. This was Stage 757's stop
after decision 0226. The table needs two runtime primitives that had no implementation:

- `RuntimeHelpers.TryGetHashCode(object)`: the object's identity hash if one was assigned, else 0, never assigning
  one. It now reads the host's identity table through `identityHashPeek` (decision 0162's table).
- `System.Runtime.DependentHandle`: the ephemeron that holds each entry. Decision 0220's amendment adds it to the
  handle table, with ephemeron marking and clearing in collections.

[Fixture](Fixture/Kernels.cs) kernels compare with the x86 CLR in Node and Edge, as a trapping build whose runs must
not fire a trap:
- `Add` and `TryGetValue`, including a key that was never hashed;
- `Remove` and `AddOrUpdate`;
- a duplicate `Add` (ArgumentException);
- a key hashed before insertion;
- an ephemeron kernel: across `GC.Collect`, `WaitForPendingFinalizers` and `GC.Collect`, a kept key's value survives
  and a dropped key's value dies.

**Stage 757** gets past the table. Its next stop is `Interlocked.Exchange` in `InitializeTlsBucketsAndTrimming`, at a
`Type.get_IsPrimitive` trap.
