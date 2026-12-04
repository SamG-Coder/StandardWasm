# 0225 · Single-scalar struct members of explicit layouts

Status: proposed in #232 (lane G1b, Claude), at the coordinator's direction.

## Problem

WinForms' `PropertyStore` keeps colors in `System.Private.Windows.Core`'s `System.Value`. That struct holds an `object` and an explicit-layout `Union`, and its `PackedColor` member is a struct around one `uint`. [Decision 0137](0137-tracing-type-layouts.md) gives nested value members of explicit layouts no slot projection, so `Value(Color)`'s `_union.PackedColor = packed` was a located -2. `BackColor` and `ForeColor` are set while every control is built, so this is on the startup path.

## Rule

A member struct whose layout is exactly one scalar field (`ExplicitValueLayouts.SingleScalar`) is that scalar at its offset:

- **Binding:** the member takes the scalar's width and slot type.
- **Store:** `UpdateSlot` reads the struct's one field and writes it as the scalar. A default struct is materialized first, so its field is zero.
- **Load:** `LoadSlot` decodes the scalar and builds the struct around it.

A constructor's own `_union.Member = value` goes through `NestedConstructorFields`, which now admits such a member of an explicit child.

### Amendment: packed member structs

The real `System.Value.PackedColor` is not one scalar. It holds `int _argb`, `short _knownColor` and `short _state`: eight bytes. The fixture above only mimicked it.

A member struct of contiguous scalar fields that fill at most eight bytes with no padding (`ExplicitValueLayouts.ViewWidth` is nonzero) is now its packed bytes in an `I64` slot:

- **Load:** `LoadSlot` shifts the slot to the member's offset and decodes its fields in declaration order, as a packed explicit value does (`ExplicitValueWasm.Unpack`).
- **Store:** `UpdateSlot` packs the fields (`Pack`) and keeps the slot's other bytes.
- **Constructors:** `NestedConstructorFields` admits such a member too.

`ViewWidth` refuses padding, misaligned fields and auto-layout sizes that are not a power of two. The packed bytes are then exactly the struct's native bytes.

The same decoding reads a whole union as such a struct. `TryGetValue<Point>` does `Unsafe.As<Union, T>(ref Unsafe.AsRef(in _union))` and then `ldobj T`. `ExactManagedReads.FoldExplicitFieldReads` now admits a packed struct `T` when the union is a packed explicit value, or when its slot 0 is an `I64` at offset 0 that an 8-byte member fills. `T` is then slot 0's first `ViewWidth` bytes.

Wider nested values keep decision 0137's diagnosis.

## Why it's exact

A struct of one field has that field's size and no padding, so its bytes are the scalar's bytes. Writing it into the union replaces exactly those bytes and leaves the others as they were, as `UpdateSlot` already does for a scalar of that width. Reading it back gives the same bytes and therefore the same struct. Overlapping members observe the same bits as on the CLR.

## Receivers

An address of such a member used as a call receiver, as in `TryGetValue`'s `ldflda _union; ldflda Union::PackedColor; call PackedColor::Extract`, is read as a value and passed as the callee's snapshot receiver ([Stage 699](../../demos/stage-699-nested-field-receivers/README.md)). A read through a copy (`var copy = _union.PackedColor; copy.Extract()`) is covered as well.

[Stage 676](../../demos/stage-676-value-union/README.md) stores a packed color through the union, then reads it back as the struct, as `int` and as `ulong`. It does the same for a three-field packed member with negative shorts, which it also reads through the receiver chain. All match the x86 CLR in Edge.
