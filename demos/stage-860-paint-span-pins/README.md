# Stage 860: Paint-path interface out parameters and struct span pins

Lane D's triage of Stage 852's paint trap list named two System.Drawing.Common rows (#232).

## SystemPens.FromSystemColor: an `out !1` slot implemented with `out object`

`FromSystemColor` calls `IDictionary<object, object>.TryGetValue(key, out object)` on `Gdip.ThreadData`. The interface
slot's signature is `bool TryGetValue(!0, !1&)`. `Dictionary<TKey, TValue>` implements it with its own `!1&`. A class
that implements `IDictionary<object, object>` with concrete types declares `object&` instead. WinForms' bundle has
such implementers. `BundleSignatures.Match` compared a by-reference parameter's element bytes before resolving them,
so `!1&` never matched `object&`. The interface slot then had no body for that class, and the call site was a -2.

When matching an implementation (interface slots and overrides, `implementationContext >= 0`), a variable and a
concrete type now compare their resolved location types, as the CLR substitutes there. A member reference keeps its
declared form, so `C<int>`'s `M(ref T)` and `M(ref int)` stay distinct overloads. Two variables still compare their
indices.

- **DictionaryOut:** `IStore<object, object>` is implemented by `Store<TKey, TValue>` (`out TValue`) and by
  `SingleSlot` (`out object`). Both are used, so the call site dispatches to either. The miss, the hit and the cached
  array match the x86 CLR in Edge. Without the fix the build stops at `SingleSlotUse` IL 0x1C.

## Graphics.DrawLines / FillRectangles: still located -2

`FillRectangles(Brush, Rectangle[])` passes `rects.AsSpan()`, a `Span<Rectangle>`, as a `ReadOnlySpan<Rectangle>`.
The callee pins it (`fixed (Rectangle* p = rects)`) for a native reader. The two span types have different
representations:
- `Span<T>` of a value type is decision 0211's view over `T[]`'s struct cells;
- `ReadOnlySpan<T>` of a blittable struct is decision 0222's read-only byte view (`StructByteSpan`).

A conversion would need a byte snapshot, which is exact only if the array isn't written while the view lives, and
nothing proves that. Both cases are therefore a located -2 at the `op_Implicit` (IL 0x06 of the array overload),
pending a shared representation agreed with decision 0222's owner.

## Run

```powershell
npm run demo -- stage-860-paint-span-pins --no-rebuild
```
