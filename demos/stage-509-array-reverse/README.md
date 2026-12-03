# Stage 509 · Array.Reverse and ConstrainedCopy

Run `npm run demo -- stage-509-array-reverse` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

Lane A found two problems on #486, both through ordinary library calls. `Array.Reverse(int[])`
compiled but threw at run time, which is a silent miscompile. `Array.ConstrainedCopy` over a
`uint[]` was reported as malformed (-1).

**Reverse.** `Array.Reverse<T>` reaches CoreLib's `SpanHelpers.Reverse<T>(ref T, nuint)`, which
dispatches on `sizeof(T)` through `Unsafe.As<T, int>(ref buf)`. The element loop is
`SpanHelpers.ReverseInner<T>`, which uses `Unsafe.Add`, `Unsafe.Subtract` and
`Unsafe.IsAddressLessThan`. In CoreLib all four have `throw new PlatformNotSupportedException()`
bodies that the JIT replaces. The compiler lowered them only when the type arguments were written
literally, so with T taken from the caller every call threw. `UnsafeCalls` now resolves T in the
caller's generic context:
- **`As<T, U>`:** a no-op when both resolve to one managed location (equal primitives, int/uint,
  long/ulong).
- **`Add`/`Subtract` over int, uint, long, ulong:** move the location's index (`OffsetLocation`).
- **`Add`/`Subtract` over char:** use the bounds-checked character element offset.
- **`IsAddressLessThan`/`GreaterThan`:** compare the indices of two locations in one owner.

Locations in different owners have no address order in this model, because the CLR's answer
depends on where the GC put each object. That comparison traps rather than inventing an order.

**ConstrainedCopy.** CoreLib's `ConstrainedCopy` is `CopyImpl(..., reliable: true)`, which runs
`Array.Copy`'s checks in the same order. It differs only for element conversions, which it rejects.
The existing Copy lowering handles only simple same-element copies, which both methods accept, so
the 5-argument ConstrainedCopy now shares it. Any other copy stays a located -2.

Cases:
- **ReverseInts, ReverseChars, ReverseLongs:** reverse a whole array.
- **ReverseRange:** reverse a sub-range of an `int[]`.
- **ConstrainedCopyUInts:** copy between `uint[]` arrays.
- **ReverseBytes:** stays a located -2 at CoreLib's self-calling
  `MemoryMarshal.GetArrayDataReference<T>` placeholder. Lane A is lowering it for bytes.

On main, the int, long and range reversals threw `PlatformNotSupportedException`. ConstrainedCopy
was a -1. All five compiled cases now match the x86 CLR in Edge.
