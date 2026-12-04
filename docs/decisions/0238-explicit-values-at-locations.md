# 0238 · Explicit-layout values at managed locations

Status: proposed in #232 (swarm G1, Claude), at the coordinator's direction (the Guid(string) row of the WinForms-runs list).

## Problem

`new Guid(string)` keeps a `GuidResult` local, an explicit-layout struct with overlapping members, and passes it by `ref`
to `TryParseGuid<char>`. The parsers write its members through the reference (`result._b = ...`), take a member's
address (`out result._a`, `ref result._d`), and call its read-only `SetFailure` on it. Explicit-layout values
([decision 0137](0137-tracing-type-layouts.md)'s slots, or one packed word) had no managed location: `ldloca` of
one that escaped was a located -2, and so were a store through a location (Stage 645), a call on one, and a member's
address.

## Rule

- **Frame cells.** An explicit-layout local whose address escapes lives in a frame cell, as other value types do. The
  cell holds the value's immutable snapshot.
- **Stores.** `stfld` through a location (a frame cell, a `ref` argument, or a value cell on the stack) reads the
  snapshot, rewrites the member's slot bytes as `UpdateSlot` does for a frame local (or the packed word), and publishes
  the new snapshot to the same cell (`ExplicitValueWasm.UpdateAtLocation`). Every alias sees the new bytes. Copies taken
  earlier keep the old ones.
- **Receivers.** A call through a location uses the method's location-receiver variant, as for sequential values
  (`MethodCompiler.UsesLocationReceiver`). The callee reads `this` at the location, so a write through another alias
  during the call is visible as in the CLR. A nonescaping `ldloca` receiver still passes its current value
  ([decision 0049](0049-read-only-value-methods.md)).
- **Member addresses.** `ldflda` of an integer member (int, long, 16-bit, byte or bool) of a value with slots, at a
  location, is a projected field address. Its selector's ordinal is the member's slot projection. The projection
  helpers read it with `LoadSlot` and write it with `UpdateAtLocation`. 16-bit and byte members add two projection
  kinds, `Packed16Scalar` (`CharacterLocation`, `Int16Location`) and `ByteScalar` (`WritableByteLocation`). They exist
  only for explicit owners: a sequential value's 16-bit and byte fields keep their other lowerings. Float, native-int,
  reference and struct members, and ref-struct owners, stay diagnosed.
- **Identity BitCast.** `Unsafe.BitCast<T, T>` over one span or non-nullable value type T is the identity
  (`Number.SpanTrim<char>`'s `BitCast<ReadOnlySpan<TChar>, ReadOnlySpan<char>>`). The CLR's size and null guards pass,
  and `ReadUnaligned` returns the same value. A reference or `Nullable<T>` argument keeps the body, where the CLR throws.

## Cost

A program that projects a 16-bit or byte member of an explicit value dispatches every `CharacterLocation`,
`Int16Location` and `WritableByteLocation` access. Each access first tests its owner inline (one `ref.test`) and uses
the ordinary vector directly. Only a projection or byte-view owner calls the helper. The amendment below gives the
measured cost.

## Amendment: byte views of a value cell (Stage 863)

Coordinator direction: Guid(string) is on the native first-JIT trace. .NET 10's `TryParseExactD` and `TryParseExactN`
write the parsed bytes through `MemoryMarshal.AsBytes(new Span<GuidResult>(ref result))`. Copying in and out isn't
exact if another alias writes the value while the span is live, so the view's owner is the value cell itself.

- **Shape.** `<T location>; newobj Span<T>(ref T); call MemoryMarshal.AsBytes<T>; stloc V` becomes `ValueByteView`. That
  is a `Span<byte>` descriptor whose owner is the cell, start 0, length sizeof(T). `ldloca V; <index>; call get_Item`
  becomes `ValueByteAddress`, and `ldloca V; call get_Length` becomes the descriptor's length. `ValueByteViews` proves
  that V is a `Span<byte>` local, stored once and otherwise only indexed. Span operations other than indexing and
  `Length` don't know this owner kind, so any other use keeps the constructor's located -2. Inside CoreLib the
  `AsBytes` target is a MethodDef, which `ByteStructReads.Generic` now matches on request.
- **Layout.** T must be a value with slots, not a ref struct, where each byte a member stores lives in exactly one
  integer slot (I32, I64 or a narrow integer). sizeof(T) is the declared size, or the members' reach rounded up to the
  largest member's alignment (at most the declared pack). GuidResult is 20 bytes, and its bytes 17–19 after the
  one-byte `_throwStyle` are padding.
- **Element access.** After the CLR's bounds check (IndexOutOfRangeException), the element location keeps the cell as
  its owner and stores `~(tag << 16 | byte offset)` as its index. Selectors are nonnegative, so in the byte projection
  helper one sign test separates a view from a member projection. The helper reads the snapshot, picks the slot that
  holds the byte, and shifts and masks it out. A write replaces that byte and publishes a fresh snapshot to the same
  cell, as a member store does. Every alias, including a member reference taken while the view is live, sees the
  bytes. Padding has no home, so reading or writing it traps (`unreachable`). The CLR would use bytes this
  representation doesn't keep.
- **Cost.** A view turns on the byte projection kind for the whole module, so every writable byte location access
  dispatches. To keep that cheap, a byte or 16-bit location tests its owner inline (one `ref.test`) and uses the
  ordinary vector directly; only a projection or view owner calls the helper. Measured with
  `demos/stage-863-value-byte-views/bench.mjs` in Edge 158.0.4370.45: 2M `ref byte` writes plus 2M reads took a
  median of 6.4–9.9 ms without a view and 6.4–9.9 ms with one, a ratio of 1.00–1.03 over three runs. Before the
  inline test, every access called the helper, and the ratio was 1.19–1.24.
- **Index walk.** `SpanOperands.ByteIndexCall` also admits a static call that takes and returns only values (Guid's
  `DecodeByte` indexes `CharToHexLookup` with `Byte.CreateTruncating(c)`), as `FindSlice` already did.

With these, Guid(string) parses `0f8fad5b-d9cb-469f-a165-70867728950e` in a trapping build in Edge and compares equal
member by member to the Guid built from its components (Stage 863's `GuidParse`, also run with the trapping build).

## Still unsupported

A plain build of Guid(string) still stops first at `TryParseExactX`'s generic `ldobj TChar` (CoreLib MethodDef 5199,
IL 425). That method handles the `{0x...}` format, not D, so a trapping build runs D. Explicit-layout ref structs are
still rejected at registration. A byte view that is copied, passed, sliced or pinned stays diagnosed.

See [Stage 862](../../demos/stage-862-explicit-value-locations) and [Stage 863](../../demos/stage-863-value-byte-views).
