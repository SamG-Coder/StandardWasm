# Stage 758 · Weak GC handles

Run `npm run demo -- stage-758-weak-gc-handles` on Windows with the .NET 10 SDK, the x86 runtime, Node and Microsoft
Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

The WinForms Edge run ended with `NotSupportedException` from `GCHandle.InternalAlloc`, because every `Control`
constructor creates a `WeakReference<T>` and the handle table accepted only normal handles. Decision 0220 adds weak
and resurrection-tracking handles:
- **Between collections,** a weak entry holds its target.
- **During a collection** (`GC.Collect` and `WaitForPendingFinalizers`), weak entries are cleared in the CLR's order:
  a short weak handle loses an unreachable target before finalization, and a resurrection-tracking handle keeps it
  until the finalizer has run.
- **Tokens are multiples of four,** so `WeakReference`'s tag bits are free.
- **Pinned handles** still throw `NotSupportedException`, as before, because an `AddrOfPinnedObject` address has no
  Wasm GC representation.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its
value for each kernel:
- **`WeakAlive` and `SetTarget`:** `WeakReference<T>`'s target, and a replaced target.
- **`Handles`:** Weak, WeakTrackResurrection and Normal `GCHandle`s: `Target`, `set_Target`, `Free` and `IsAllocated`.
- **`CollectedAfterGc`:** a target reachable only through a weak reference is gone after `GC.Collect`.
- **`HeldAcrossCollect`:** a weak handle keeps a target that a strong reference still holds.
- **`Resurrection`:** a finalizable target behind a short and a long `WeakReference`. After `GC.Collect`, only the
  long one still sees it. After the finalizer runs and another collection, neither does.

Each kernel is compiled as a trapping build. CoreLib's `WeakReference<T>` also reaches its COM-object path, which only
a handle tagged as a COM object takes. That path compiles as a trap, and its native imports are stubs that fail the
stage if they are ever called. No kernel may fire a trap.
