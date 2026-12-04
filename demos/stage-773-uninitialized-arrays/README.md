# Stage 773 — Uninitialized arrays

`GC.AllocateUninitializedArray<T>` allocates large or pinned arrays through its local function
`AllocateNewArrayWorker`, which calls the `GC.AllocateNewArray` QCall with an `ObjectHandleOnStack`
result. Its `ldloca` was a located -2 (#232's startup row).

Decision 0219's body substitution (`FrameworkBodies`) replaces the worker in the .NET 10.0.10 CoreLib
(matched by row, name and the FNV-1a hash of its 61-byte body) with `ldarg.0; newarr !!0; ret`. The
array's initial contents are unspecified, so zeroed elements are valid. A Wasm GC array never moves, so a
pinned array needs nothing more. A different CoreLib keeps its own body and its located trap.

Cases, an ordinary net10.0 library compared with the x86 CLR in Edge:
- **LargeInts**, **LargeBytes**: lengths above the small-array threshold.
- **PinnedLongs**: `pinned: true`, which always takes the worker.
- **NegativeLength**: throws `OverflowException`.

```powershell
npm run demo -- stage-773-uninitialized-arrays
```
