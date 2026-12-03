# Stage 647 · `ReadOnlySpan<string>`

Run `npm run demo -- stage-647-string-spans` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

`MemoryExtensions.Split(ReadOnlySpan<char>, Span<Range>, char)` [CoreLib MethodDef 6685] starts with a
default `ReadOnlySpan<string>` (#593, after [Stage 642](../stage-642-range-spans/README.md)). Spans of
strings had no representation, so its `initobj` was a located -2.

[Decision 0213](../../docs/decisions/0213-string-spans.md) gives `ReadOnlySpan<string>` its own span type.
The owner is `string[]`'s vector, so element reads give strings. The `SplitCore` closure also
needed two more span forms:

- **Another span's `Length` in a `Slice` argument:** `String.MakeSeparatorList` slices with
  `index + separator.Length`.
- **`Span<int>` to `ReadOnlySpan<int>`:** `ValueListBuilder<int>.AsSpan()` converts its span, which
  may be a native view of `stackalloc int[128]`.

The fixture is an ordinary net10.0 library:

- **DefaultEmpty:** `default` is empty.
- **OverArray, Slices:** read the elements of a span over a `string[]` and of its slices.
- **SeesArrayStores:** a store into the array is seen through the span.
- **NullArray:** a null `string[]` converts to the empty span.
- **OutOfRange:** an index past the end throws `IndexOutOfRangeException`.
- **RangeConstructor, RangeChecks:** `new ReadOnlySpan<string>(array, start, length)`, the form
  `String.JoinCore` uses [CoreLib 2598, IL_0035]. A bad range throws `ArgumentOutOfRangeException`, and a
  null array admits only `(0, 0)`.
- **ValueRangeConstructor:** the same constructor on a `Span<Range>` local, initialized in place
  (`ldloca; ...; call .ctor`). A store through it is seen in the array.

All ten match the x86 CLR in Edge.

Three cases still stop at a located -2, and the runner checks it:

- **SplitRanges** (`MemoryExtensions.Split` with a char) and **SplitStrings** (`String.Split(string[],
  ...)`): both get past every span site, including `ValueListBuilder<int>`.
- **The stop:** `ProbabilisticMap..ctor` [CoreLib MethodDef 15178, IL_003b], reached through
  `IndexOfAny`. It does `ref uint map = ref this._e0`, a value-type field `ldflda` stored to a byref
  local; #605 reports it as a located -2. That site isn't a span; lane G1b owns it.
- **JoinStrings** (`string.Join` over a whole array and over part of it): gets past both span
  constructors and stops in `String.JoinCore` [CoreLib 2608, IL_00e5] at
  `ref Unsafe.Add(ref result._firstChar, n)`, a write into the string being built.
