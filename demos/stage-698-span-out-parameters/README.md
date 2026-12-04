# Stage 698 · Span out parameters

To run it, use `npm run demo -- stage-698-span-out-parameters` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

`Icon.Initialize`, on the WinForms startup path (#232), reads its icon directory with `SpanReader<byte>.TryRead(count, out ReadOnlySpan<ICONDIRENTRY> entries)`:
- The caller passes `ldloca entries` to an `out` span parameter.
- The callee assigns through that parameter, either `value = default` (`ldarg; initobj`) or `value = CreateReadOnlySpan(..)` (`ldarg; …; stobj`).

A `ref`/`out` span had no location type, so both sides were -2. Lane C2 owns the byte view of `ReadOnlySpan<ICONDIRENTRY>`; this stage gives such spans a location to pass through.

## What changed

- **Span locations:** `ref`/`out` parameters of the six span kinds get a location type each, holding the same span type. The kinds are `ReadOnlySpan<char>`, `Span<char>`, `ReadOnlySpan<byte>`, `Span<byte>`, `ReadOnlySpan<int>` and `Span<int>`.
  - The codes are 0xB0–0xB5 ([decision 0231](../../docs/decisions/0231-span-locations.md)), and 0xB6 is reserved for lane C2's `StructByteSpan`.
  - The location is the usual (owner, index) pair over a one-element cell of the shared object vector, which holds the span descriptor.
  - Only the same span type is assignable through it.
- **The callee:** `ldobj`, `stobj` and `initobj` through a span location read the cell, write it, or store null. Null is the descriptor of an empty `default` span.
- **The caller:** a span local (not a parameter) whose address `SpanOperands` has no lowering for, such as `ldloca s` passed to an `out`/`ref` span parameter, moves into such a cell for its whole frame, as a class-typed local does.
  - Every load and store of the local uses the cell, and its address is the span location.
  - In-place span constructions that target the local (`ByteArrayAsSpan`, `ValueArrayRangeSpan`, the native views) store their result into the cell rather than the frame's unused local.
  - Because the local *is* the cell, the callee's write is visible at once. A write followed by a throw is still seen by the caller's handler, as on the CLR.
- **Byref span locals** (Roslyn's `ref Span<T>` temporaries) keep decision 0104's placeholder and `ByrefSpanLocals`, as before.
- **Scope:** CoreLib's own span locals keep their earlier diagnosis. Its `TryGetSpan(.., out ReadOnlySpan<char>)` callers would lend `SpanHelpers.IndexOfChar` a read-only `ref char`, which it can't take, and that would trap `String.Split` (Stage 665). Decision 0231 explains this.

[Decision 0231](../../docs/decisions/0231-span-locations.md) records the rule.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **`OutSlice` and `OutDefault`:** TryRead's shape, a slice or `default` assigned through `out ReadOnlySpan<byte>`, read back through `Length`, `IsEmpty` and the indexer.
- **`RefAdvance`:** `ref ReadOnlySpan<char>` advanced twice by the callee.
- **`OutWritable`:** `out Span<int>`, then writes through the span reach the array.
- **`OutBeforeThrow`:** the callee assigns the out span and throws, and the caller's handler reads the assigned span.
