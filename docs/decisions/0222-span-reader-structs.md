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
