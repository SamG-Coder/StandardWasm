# 0211 · `Span<T>` of value-type elements

Status: proposed in #593 (Claude, swarm G1).

## Problem

CoreLib's `FrameworkName..ctor` does `Span<Range> ranges = stackalloc Range[4]` and hands the span to
`MemoryExtensions.Split`, which stores `Range` values into it. Spans exist only for primitive and
reference elements: object, char, byte/bool, short, int/uint and long (#273). Any other `Span<T>` is
compiled as an ordinary struct. So CoreLib's own `Span<T>` constructor body runs and stops at
`stfld _reference`, a byref field, and `FrameworkName` stops at the `stloc` of the stackalloc'd span
(a located -2 on lane G's #232 list).

## Rule

`Span<T>`, where `T` is a value type with a managed layout (not explicit, not a ref struct), gets
its own span stack type, `ValueSpan(T)`, numbered `16384 + T`'s layout id. That range is free:
class layouts are `0x400..0x1400` and reference locations start at 32768. `IsSpan` includes the
family, so locals, parameters, spills, fields of ref structs and the Wasm descriptor type are
the same as every other span: the `(owner, start, length)` struct with a traced owner.

The owner is the element vector that `T[]` already uses (decision 0067). Each slot holds a nullable
cell, and a null slot reads as `default(T)`.

- **`T[]` conversion:** `newobj Span<T>(T[])` and `Span<T>.op_Implicit(T[])` view the whole array. A
  null array gives the empty span, as on the CLR.
- **`stackalloc`:** `ldc n; conv.u; sizeof T; mul.ovf.un; localloc; ldc n; newobj Span<T>(void*, int)`
  with the same non-negative constant `n` in both places becomes a fresh vector of `n` null cells.
  - **Why it is exact:** the pointer is consumed by the constructor alone, so no code can observe
    that the storage isn't on the stack. The cells read as zeroed `T`, which is what the CLR gives
    with `localsinit`; without it the contents are unspecified, and zero is a valid refinement
    (decision 0051).
  - **Lifetime:** the vector lives as long as a copy of the span. That's longer than the frame, but
    unobservable, since a span can't outlive its frame in verifiable code.
  - **Still diagnosed:** a stackalloc whose pointer has other uses, or whose count isn't that
    constant pair, stays a located -2.
- **`get_Item(int)`:** on a span local, argument or ref-struct field (`ldloca`, `ldarga`, `ldflda`),
  it checks `(uint)index < (uint)length` and then takes the cell at `start + index` with the same
  code as `ldelema T` (`ValueArrayWasm.Take`). It gives the `ValueLocation(T)` that struct array
  elements give, so reads, stores and value-type instance calls through it reuse decision 0067's
  cells, and every copy of the descriptor sees the same element. An out-of-range index throws
  `IndexOutOfRangeException`, as the CLR's `Span<T>` indexer does.
- **`Length`, `IsEmpty`, `Slice(int)` and `Slice(int, int)`:** they only read the descriptor, as for
  primitive spans. A bad range throws `ArgumentOutOfRangeException`.

## Not covered

`ReadOnlySpan<T>` of value types, `Span<T>(void*, int)` over memory that isn't a stackalloc in the
same method, `MemoryMarshal` casts, and `CopyTo`, `Fill` and `Clear` on value spans. Each stays a located -2 until a fixture needs it.

## Evidence

[Stage 642](../../demos/stage-642-range-spans/README.md) is an ordinary net10.0 library that stores,
reads and folds `Range` values in spans over a `Range[]` and over `stackalloc`. All four cases
match the x86 CLR in Edge. `FrameworkName..ctor` gets past its `Span<Range>`. It and
`MemoryExtensions.Split` stop at the next located -2, which isn't about value spans (#593).
