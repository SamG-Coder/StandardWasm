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

A program that projects a 16-bit or byte member of an explicit value sends every `CharacterLocation`,
`Int16Location` and `WritableByteLocation` access through a projection helper. The helper is one marker test before
the ordinary vector access.

## Still unsupported

.NET 10's `TryParseExactD` and `TryParseExactN` write the parsed bytes through
`MemoryMarshal.AsBytes(new Span<GuidResult>(ref result))`. That is a writable byte view of the explicit value at its
location, which no span owner represents. Guid(string) is diagnosed there in a trapping build. A plain build stops
first at `TryParseExactX`'s generic `ldobj TChar` (CoreLib MethodDef 5199, IL 425). Explicit-layout ref structs are
still rejected at registration.

See [Stage 862](../../demos/stage-862-explicit-value-locations).
