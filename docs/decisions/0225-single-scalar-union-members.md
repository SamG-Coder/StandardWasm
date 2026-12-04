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

Wider nested values keep decision 0137's diagnosis.

## Why it's exact

A struct of one field has that field's size and no padding, so its bytes are the scalar's bytes. Writing it into the union replaces exactly those bytes and leaves the others as they were, as `UpdateSlot` already does for a scalar of that width. Reading it back gives the same bytes and therefore the same struct. Overlapping members observe the same bits as on the CLR.

## Not covered

An address of such a member used as a call receiver, as in `TryGetValue`'s `ldflda _union; ldflda Union::PackedColor; call PackedColor::Extract`, stays a located -2. It needs a receiver over the slot's bits. Making it a by-value read gave a malformed call, because the member struct's methods bind an address receiver. A read through a copy (`var copy = _union.PackedColor; copy.Extract()`) is covered.

[Stage 676](../../demos/stage-676-value-union/README.md) stores a packed color through the union, then reads it back as the struct, as `int` and as `ulong`. All three match the x86 CLR in Edge.
