# Stage 813 · Fixed-buffer elements

CoreLib's `BitVector256` (the bitmap behind some `SearchValues`) is a struct with `fixed uint _values[8]`. `Set` and `Contains` index it through `this`: `ldarg.0; ldflda _values; ldflda FixedElementField; <byte offset>; add; [dup;] ldind.u4 [...; stind.i4]` (#232, first JIT #943, @0x1c). The buffer is an inline-array struct of eight fields, and Wasm GC struct fields can't be indexed at run time, so this was -2.

**Element locations.** `FixedBufferElements` handles exactly this shape, with 4- or 8-byte elements, following `FlatInlineArrays`' design for class fields. The element address becomes an i32 holding the byte offset, always over `this`. `this` is argument 0, which the method never stores, so `this` at the access is `this` at the address.

- **`ldind`** reads `this`'s current buffer and selects element `offset / width` through a compare chain.
- **`stind`** rebuilds the buffer with that one element replaced and stores it into the location `this` refers to, as a field store does. Copies keep their own values.
- **Snapshot receivers:** stores through a snapshot receiver stay diagnosed (decision 0049).
- **Bad offsets:** an offset that is misaligned or outside the buffer traps. On the CLR it would reach memory outside the buffer.

`Probe.All` sets and tests bits of an ordinary library struct of the same shape: in a class field, in a local, and in a copy taken before a later `Set`. It also reads raw words. A decision 0180 trapping build runs it in Edge, where it matches the x86 CLR without reaching a trap.

The oracle also records a `SearchValues` search over Latin-1 characters. For that set, `SearchValues` chooses `BitmapCharSearchValues`, whose `IndexOfAny` copies a read-only span reference into `ref` locals. That is a separate gap.

```sh
npm run demo -- stage-813-fixed-buffer-elements
```
