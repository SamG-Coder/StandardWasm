# Stage 861: Struct span pins over T[]'s cells

[Decision 0222's amendment](../../docs/decisions/0222-span-reader-structs.md): System.Drawing's `Graphics.DrawLines(Pen, Point[])` and
`FillRectangles(Brush, Rectangle[])` pass `points.AsSpan()` as a `ReadOnlySpan<T>`, and the span overload pins it for GDI+, which only
reads the elements. `Span<T>` to `ReadOnlySpan<T>` now keeps T[]'s struct cells as the view's owner. A read-only pin copies the
elements to a shadow-stack block through T's native layout.

The fixture is an ordinary net10.0 library. Its span overloads read the pinned elements in place (`Pt point = p[i]`), the other
read-only use the proof accepts. GDI+'s own inputs are on `NativeInputPins`' allowlist.

- **PointArrays:** an array with a field written after construction, a default element, and a negative coordinate, then an empty
  array, whose pin is null.
- **RectangleArrays:** pins before and after an element store, so the second pin sees the store.
- **PartialView:** `AsSpan(1, 2)`: the view's start and length scale by `sizeof(T)`.
- **ByteView:** a `ReadOnlySpan<Pt>` over a `byte[]` (SpanReader's `CreateReadOnlySpan(ref As<byte, T>(ref GetReference(bytes)), n)`),
  pinned through the same overload. The pin copies the bytes.
- **ElementReads:** `points[i].X` over the cell owner, a whole and a partial view.

Every case matches the x86 CLR in Edge. A writable pin (`Span<T>` of a struct), or a pinned pointer passed to a managed method,
stays a located -2 (Stage 860).

## Run

```powershell
npm run demo -- stage-861-struct-span-pins --no-rebuild
```
