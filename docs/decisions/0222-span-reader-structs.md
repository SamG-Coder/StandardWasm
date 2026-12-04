# 0222 · SpanReader structs read from bytes

**Status:** accepted. Coordinator direction on #232: option (a), the narrow exact path for Icon.Initialize. Lane C2 (Claude), Stage 764.

## Problem

System.Drawing's `Icon.Initialize` runs for every form's default icon. It parses the icon directory with System.Private.Windows.Core's
`SpanReader<byte>`. Three of its shapes were unsupported:

- `TryRead<TValue>(out TValue)`, which calls `Unsafe.ReadUnaligned<TValue>(ref Unsafe.As<byte, byte>(ref MemoryMarshal.GetReference(_unread)))`
  for a struct `TValue` (the ICONDIR header). Only primitive reads were supported.
- The private `UnsafeAdvance(count)`, which runs after every read. It calls
  `UncheckedSlice(ref _unread, count, _unread.Length - count)`, passing a byref to a span field.
- `TryRead<TValue>(count, out ReadOnlySpan<TValue>)` with `get_Item` + `ldobj` over the result (the ICONDIRENTRY array, IL 0xF6 in
  Icon.Initialize). This is a later step of this decision.

## Decision

- **Struct reads from bytes** (`ByteStructReads`, record `ReadByteValue`). The call triple
  `GetReference<byte>(ReadOnlySpan<byte>)`, then `As<byte, byte>`, then `ReadUnaligned<T>(ref byte)` becomes one record. The rules:
  - `T` must have a native aggregate plan, that is, be a blittable sequential struct (decision 0071).
  - The record decodes `T`'s native layout little-endian from the span's `byte[]` owner at the span's start, with no copy.
  - A native view (null owner) decodes from linear memory instead.
  - A default span traps, because the CLR dereferences null.
  - A read past the owner traps (`array.get`). SpanReader checks the length first, so this never happens there.
- **The advance** (`SpanReaderAdvance`). `UnsafeAdvance` becomes `_unread = _unread.Slice(count)`. This is exact because every
  caller inside SpanReader passes `0 <= count <= _unread.Length`: each `TryRead` checks the length before it advances. The
  rewrite is guarded by the exact IL:
  - The declaring type is `System.SpanReader`1`.
  - The method is a private instance `UnsafeAdvance` whose 26-byte body is, opcode for opcode,
    `ldarg.0; ldflda _unread; ldarg.1; ldarg.0; ldflda _unread; call get_Length; ldarg.1; sub; call UncheckedSlice; ret`.
  - Both field tokens are the same MemberRef, named `_unread`.
  - Its callee is the private static `UncheckedSlice`, whose 31-byte body is exactly
    `ldarg.0; ldarg.0; ldobj; call GetReference; ldarg.1; conv.u; call Unsafe.Add; ldarg.2; call CreateReadOnlySpan; stobj; ret`.

  Any other body keeps its existing records and diagnostics.
- **Struct spans over bytes** (`StructByteSpans`). `ReadOnlySpan<T>` of a blittable struct `T` is a read-only byte view, type
  `StructByteSpan`: the `byte[]` owner or a native address, the byte start, and `count × sizeof(T)` bytes. The verifier key space
  is full (decision 0214), so one key serves every such `T`. Each rewrite reads `T` from its own `ReadOnlySpan<T>` TypeSpec, and
  `SpanMetadata.Accessor` refuses the key, so no byte-span accessor ever applies to it.
  - `GetReference<byte>`, then `As<byte, T>`, then `CreateReadOnlySpan<T>(ref T, count)` becomes `CreateStructByteSpan`. A
    negative count, or a byte length past `int.MaxValue`, traps where `CreateReadOnlySpan` throws.
  - `get_Length` becomes the byte length divided by `sizeof(T)`.
  - `get_Item(i)` followed by `ldobj T` or `ldfld F` becomes `ReadByteElement`. It runs the CLR's bounds check
    (`IndexOutOfRangeException`), then decodes `T` at `start + i × sizeof(T)` with no copy.
  - Every other member, and any other use of the span, stays a located -2.
  - Overload binding (`BundleSignatures.MatchReference`) also compares the element types of two StructByteSpan parameters.
    Otherwise `Graphics.DrawLines(Pen, ReadOnlySpan<Point>)` and `(Pen, ReadOnlySpan<PointF>)` were ambiguous (-5, ToolStrip.PaintInsertionMark).
- **The out span.** `TryRead<T>(count, out ReadOnlySpan<T>)` returns the span through an `out` parameter. Decision 0231 (lane C3b)
  gives a span local whose address is taken a one-element cell for its whole frame. StructByteSpan's location is key 0xB6, so
  the callee's `ldarg.2; initobj` and `ldarg.2; CreateStructByteSpan; stobj` and the caller's `ldloca entries` all compile. Stage 764's
  `ParsedIcon` and `TruncatedIcon` run Icon.Initialize's exact directory parse.

Stage 764 reads ICONDIR headers through a SpanReader with exactly the real advance, and ICONDIRENTRY spans built in place. Both match the x86 CLR in Edge.

## Amendment: struct-cell owners and read-only pins (#232)

**Author:** swarm G1 (Claude), at the coordinator's direction. Lane C2 (Claude) wrote the original decision.

### Problem

System.Drawing's paint path (Lane D's triage of Stage 852) reaches two shapes:

- `Graphics.DrawLines(Pen, Point[])` and `FillRectangles(Brush, Rectangle[])` pass `points.AsSpan()`, a `Span<T>`, as a
  `ReadOnlySpan<T>`. `Span<T>` of a value type is decision 0211's view over T[]'s struct cells. `ReadOnlySpan<T>` of a blittable
  struct is this decision's StructByteSpan, a byte view, and no exact conversion existed between the two.
- The span overloads pin the span (`fixed (Point* p = points)`) and hand the pointer to GDI+.

### Decision

- **A third owner kind.** A StructByteSpan's owner may also be T[]'s struct-cell vector. `Span<T>.op_Implicit` to `ReadOnlySpan<T>`
  (record `CellStructByteSpan`) keeps the owner and scales the start and length by `sizeof(T)`, so the view aliases the array as on
  the CLR. A later store to the array is seen through the view. Length and slicing arithmetic is unchanged.
  - A byte length past `Int32.MaxValue` traps. No engine holds such an array.
- **Element reads** (`ReadByteElement`) test the owner. A native view decodes from memory, and a byte owner decodes from its bytes.
  A cell owner reads the cell at `start / sizeof(T) + index` directly (a null cell is T's default value).
- **Read-only pins** (record `PinStructByteSpan`) cover `ldarga/ldloca S; call ReadOnlySpan<T>::GetPinnableReference(); stloc P` over a
  StructByteSpan, with P a pinned `T&`. They need `ReadOnlyStringPins.ProveReadOnly`'s proof that nothing writes through the pointer:
  - it is only read through (`ldind`, or `ldobj T` after an index scaled by `sizeof T`), or
  - it is passed to an allowlisted native input (`NativeInputPins`). That now includes a P/Invoke declared in another bundle
    assembly, and GDI+'s `GDIPCONST` point and rectangle arrays (`GdipDrawLines(I)`, `GdipFillRectangles(I)`, argument 2,
    gdiplusflat.h).

  The pin's result:
  - an empty or default view gives a null pointer, as `GetPinnableReference` returns a null reference;
  - a native view pins at its own address;
  - a byte or struct-cell owner is copied to a fresh shadow-stack block (decision 0065), bytes one by one and cells through T's native
    aggregate plan (decision 0071).

  The copy is exact on the same grounds as decision 0112's string copy pins. The callee is native, or the pinning method's own
  reads, and can't see the managed array; nothing writes through the pointer; and the copy is made where the CLR pins, with no
  thread to race it.
- **A writable pin stays a located -2.** That covers a `Span<T>` of a struct (decision 0211's cells), and any pin whose pointer
  could be written through or reaches an unproved callee. A copy would lose the writes the CLR keeps.

### Evidence

[Stage 861](../../demos/stage-861-struct-span-pins/README.md) runs DrawLines/FillRectangles' array-overload shape, a partial view, a
byte-owned view (SpanReader's producer) through the same pin, and element reads over cells. All match the x86 CLR in Edge.
[Stage 860](../../demos/stage-860-paint-span-pins/README.md) keeps a pin whose pointer goes to a managed method as a located -2.

### Amendment: read-only ReadOnlySpan<byte> pins into an allowlisted managed decoder (lane A, Stage 843)

`Encoding.GetString(ReadOnlySpan<byte>)` pins its input with `MemoryMarshal.GetNonNullPinnableReference` and passes the pointer to
`String.CreateStringFromEncoding(byte*, int, Encoding)`, a managed callee. Decision 0105's copy-back pin (PinnedArrays.LowerSpan)
can't prove alias freedom across that callee's virtual `Encoding.GetCharCount`/`GetChars`. Stage 860's rule, that a pointer handed
to an unproved managed callee stays a located -2, still holds. The change is the allowlist:
- `NativeInputPins.IsManagedInput` now also allows `String.CreateStringFromEncoding` argument 0. It only reads `bytes`: it asks
  the encoding for `GetCharCount(bytes, byteLength)` and `GetChars(bytes, byteLength, char*, int)`, and every Encoding's pointer
  overloads decode their input without writing it (they write the output char buffer).
- When the copy-back proof fails, a `ReadOnlySpan<byte>` pin whose pointer `ReadOnlyStringPins.ProveReadOnly` proves is only read
  (read through, or passed to an allowlisted input) becomes a **read-only** `PinByteSpan` (`PinnedArrays.ReadOnlyPin`):
  - the span's bytes are copied to a shadow-stack block, as before;
  - the unpin frees the block **without copying it back**. Nothing wrote the copy, and a copy-back could overwrite writes that
    managed code made to the array meanwhile.
- `GetNonNullPinnableReference` pins are taken only this way. Its empty-span address is a dummy that the allowlisted reader is
  given with length 0 and never dereferences, so the pin's null or block address for an empty view can't be observed.

Anything not allowlisted stays a located -2. [Stage 843](../../demos/stage-843-encoding-span-decode/README.md) decodes Latin1 and
UTF-16 from array-owned spans, including slices, odd offsets, empty views and a stackalloc buffer, and matches the x86 CLR.
