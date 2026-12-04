# 0231 · Span locations for `out` and `ref` span parameters

Status: proposed in #232 (lane C3b, Claude), agreed with lane C2 for `Icon.Initialize`.

## Problem

`Icon.Initialize`, on the WinForms startup path, calls `SpanReader<byte>.TryRead(count, out ReadOnlySpan<ICONDIRENTRY>)`:
- The caller passes `ldloca` of its span local.
- The callee writes through the parameter, either `ldarg; initobj` or `ldarg; …; stobj`.

A managed reference to a span had no verifier type, so both sides were located -2. CoreLib does the same in many places, such as `string.TryGetSpan(int, int, out ReadOnlySpan<char>)` in `CompareInfo.IndexOf` and `Ordinal.IndexOf`.

## Rule

- **Location types.** Each of the six represented span kinds gets a location type: `ReadOnlySpan<char>`, `Span<char>`, `ReadOnlySpan<byte>`, `Span<byte>`, `ReadOnlySpan<int>` and `Span<int>`.
  - The codes are 0xB0–0xB5 (`SignatureTypes.CharacterSpanLocation` … `WritableInt32SpanLocation`), clear of lane B's 0xA0–0xA7 and lane C2's 0x9A (`StructByteSpan`). 0xB6 is reserved for `StructByteSpan`'s location.
  - `CellValue` gives the span type, and only the same span type is assignable through the location.
- **Carrier.** The location is decision 0042's (owner, index) pair over a one-element cell of the shared object vector. The cell holds the span descriptor; null is the empty `default` span. `IsManagedLocation` includes these types, so spills, root tracing and heap typing follow object locations.
- **Signatures.** A `ref`/`out` span parameter or result has the location type (`ManagedReferenceSignatures.ElementLocation`). A `ref Span<T>` *local* keeps decision 0104's placeholder and `ByrefSpanLocals`.
- **Callee.** `ldobj`, `stobj` and `initobj` with the span's TypeSpec become `LoadManagedCell`, `StoreManagedCell` and `ClearManagedCell` over the cell. A read casts the cell's `eqref` back to the span heap type.
- **Caller.** A span *local* whose address `SpanOperands` has no lowering for moves into such a cell for its whole frame, as a class-typed local does (`frameCells`).
  - Every load and store of it uses the cell, and its address is the location.
  - In-place span constructions that target the local store their result into the cell (`BranchWasm.StoreSpanTarget`).
  - A span parameter's address keeps its earlier diagnosis.
- **Scope.** CoreLib's own span locals keep their earlier diagnosis.
  - Its `string.TryGetSpan(.., out ReadOnlySpan<char>)` callers (`CompareInfo.IndexOf`, `Ordinal.IndexOf`) would otherwise compile, and they lend `SpanHelpers.IndexOfChar` a read-only `ref char`.
  - Under `ReadOnlyCharacterCalls`, that demand makes `IndexOfChar` a trap for every caller, `String.Split` included, because it reinterprets the `ref char` as `ref short`.
  - Withdrawing a failed demand instead moves unrelated callee failures to their callers and costs a whole-program re-emit each time, so it isn't done here. A read-only `ref short` would let `IndexOfChar` take the lend; that's the follow-up that lifts this scope.

## Why it's exact

The local *is* the cell for its whole lifetime, so there's no copy to write back:
- the callee's writes are visible at once, including a write followed by a throw;
- every alias of the local reads and writes the same storage.

The span descriptor itself is the same value an ordinary span local holds. The verifier admits a span location only where the exact span type is expected, so a mismatched use stays a located -2.

## Not covered

- Spans of other element types (decision 0211's value spans, reference spans) have no location yet. Lane C2 represents `ReadOnlySpan<T>` of a blittable struct as a `ReadOnlyByteSpan` byte view; it then uses `ReadOnlyByteSpanLocation` with no further change.
- CoreLib's span locals (see Scope).
- A span local's address used as the receiver of a span member that `SpanOperands` doesn't lower stays -2, now located at the call.

[Stage 700](../../demos/stage-700-span-out-parameters/README.md) checks:
- `out ReadOnlySpan<byte>` with a slice or `default`;
- `ref ReadOnlySpan<char>` advanced by the callee;
- writes through an `out Span<int>`;
- an out assignment followed by a throw.

All match the x86 CLR in Node and Edge.
