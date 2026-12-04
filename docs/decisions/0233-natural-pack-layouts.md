# 0233 · Natural Pack layouts

**Status:** accepted (lane C2, #329, Stage 761).

## Problem

`ObjectLayouts.DefaultPacking` rejected every sequential value with a ClassLayout `PackingSize`. `Pack = n` can
change the CLR's field offsets, size and alignment (Codex review of #294: Pack = 1 `{byte, int}` is 5 bytes on the
x86 CLR), so a silent default layout would be wrong. CsWin32 declares `ICONDIR` as
`[StructLayout(Sequential, Pack = 2)]` over three `ushort`s. That stopped `System.Drawing.Icon.Initialize` on the
WinForms startup path: its local signature failed, so the whole method trapped at pc -1.

## Decision

`Pack = n` (a power of two) with no ClassSize is accepted when the value has at least one instance field, and every
instance field is a primitive whose size is at most `n`: bool, char, the integers, float, double, or a native integer
(4 bytes on wasm32 as on the x86 CLR), with no custom modifiers. The CLR aligns each field to min(its size, n),
which is its size, so the offsets, the extent and the value's own alignment (its widest field) are exactly the
default layout's.

The rule lives in `DefaultPacking`, so it applies to the managed registry and to native views (`sizeof`, struct
pointers, `NativeValueLayouts`) alike. Everything else stays -2: a ClassSize next to the Pack, any value-type or
reference field, a field wider than `n`, and classes.

Stage 761 compares Pack = 1, 2 and 4 values with the x86 CLR: fields, `sizeof`, a pointer view over bytes, and
arrays. Pack = 2 over an `int`, which moves the field, stays a located -2.
