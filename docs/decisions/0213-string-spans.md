# 0213 · `ReadOnlySpan<string>` over `string[]`

Status: proposed in #593 (Claude, swarm G1).

## Problem

`MemoryExtensions.Split(ReadOnlySpan<char>, Span<Range>, char, StringSplitOptions)` [CoreLib MethodDef
6685] starts with `initobj ReadOnlySpan<string>` and passes that default span to `SplitCore`.
`String.Split(string[], ...)` views its separators the same way, and
`String.MakeSeparatorListAny(ReadOnlySpan<char>, ReadOnlySpan<string>, ...)` reads them. The only
reference-element span was `ReadOnlySpan<object>` (`ObjectSpan`, decision 0069). Any other
`ReadOnlySpan<T>` was compiled as an ordinary struct, and its `initobj` was a located -2.

## Rule

`ReadOnlySpan<string>` gets its own span stack type, `ReferenceSpan(string)`, numbered
`24576 + String`. That range is above the value spans of decision 0211 (16384 + class layout ids,
up to 21504) and below reference locations (32768). `IsSpan` includes it, so locals, parameters,
spills and the Wasm descriptor are every span's `(owner, start, length)` struct.

The owner is `string[]`'s registered vector. Decision 0195 makes every reference array exactly its
element's vector, so a `string[]` value is always that vector.

- **`string[]` conversion:** `newobj ReadOnlySpan<string>(string[])` and `op_Implicit(string[])` view
  the whole array. This is decision 0211's `ValueArrayAsSpan` record with a string-span operand. A
  null array gives the empty span, as on the CLR.
- **`(string[], int start, int length)`:** `String.JoinCore`'s form. It takes the whole-array view and
  slices it with the CLR's checks: `ArgumentOutOfRangeException` unless `start <= length` and
  `count <= length - start`. A null array admits only `(0, 0)`, which gives the default span. The same
  record (`ValueArrayRangeSpan`) serves decision 0211's value spans. It covers `newobj`, and
  `ldloca; array; start; length; call .ctor` on a span local, which initializes the local in place.
- **`default`:** a null descriptor, as for every span.
- **`get_Item`:** the existing read-only `SpanRead` fusion (`get_Item` then `ldind.ref`). It checks
  `(uint)index < (uint)length`, reads the vector element, and gives a `string`. An out-of-range index
  throws `IndexOutOfRangeException`.
- **`Length`, `IsEmpty`, `Slice`:** they read the descriptor, as for the other read-only spans.

Other `ReadOnlySpan<T>` and `Span<T>` of reference types stay as before (a located -2 at first use)
until a fixture needs them. Typing them would use the same family, keyed by `T`'s layout id.

## Also in this change

The `SplitCore` closure needed two more span forms:

- **Another span's `Length` in a `Slice` argument.** `String.MakeSeparatorList` does
  `source = source.Slice(index + separator.Length)`. `ldarga separator; call get_Length` only
  reads that other descriptor, so it can't replace the receiver's. The `Slice` binding accepts it
  as one integer argument, and the other address is lowered to `Load` and `SpanLength` on its own.
- **`Span<int>` to `ReadOnlySpan<int>`.** `ValueListBuilder<int>.AsSpan()` returns
  `_span.Slice(0, _pos)` through `op_Implicit`. The descriptor is unchanged. A `Span<int>` may be a
  native view of a `stackalloc` (`SplitCore`'s `stackalloc int[128]`), so `ReadOnlySpan<int>` reads
  and slices now use the native-or-managed owner test that `Span<int>` already uses.

## Evidence

[Stage 647](../../demos/stage-647-string-spans/README.md) is an ordinary net10.0 library that
converts, slices and reads `ReadOnlySpan<string>`. Its six string-span cases match the x86 CLR in
Edge. `MemoryExtensions.Split` and `String.Split(string[], ...)` get past every span site, and both
stop at `ProbabilisticMap..ctor`, which isn't a span site.
