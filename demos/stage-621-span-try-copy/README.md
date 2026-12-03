# Stage 621 · Span TryCopyTo

Run `npm run demo -- stage-621-span-try-copy` on Windows with the .NET 10 SDK, the x86 runtime, Node and Microsoft
Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

CoreLib's `CultureData.NormalizeCultureName`, on WinForms' startup culture path, was a trapped method. It stopped at
IL 0xD2:

```csharp
Span<char> buffer = stackalloc char[ICU_ULOC_FULLNAME_CAPACITY];
...
if (!extension.IsEmpty && extension.TryCopyTo(buffer.Slice(bufferIndex)))
```

Span lowering is pattern-based. A `ReadOnlySpan<char>` source could be copied into a writable frame span only as
`CopyTo(destination.Slice(other.Length))`, and `TryCopyTo` was not recognized at all. Taking the source's address
for any other destination was a located -2.

Now:
- **Destinations.** `SpanOperands.Bind` also accepts the writable frame span itself, or its `Slice(i)` with a
  local or constant index, for both `CopyTo` and `TryCopyTo`. The destination's own `Slice` is lowered when its
  address is visited, as before.
- **`TryCopyTo`.** It is recognized by `SpanMetadata.IsCharacterCopyTo(..., tryCopy: true)` (`bool
  TryCopyTo(Span<char>)`) and becomes the `TryCopyCharacterSpan` record (lane A record id 600).
  `CharacterSpanCopyWasm.Copy` emits it in try mode. A source that fits is copied, through the same managed,
  native and mixed paths as `CopyTo`, and the result is 1. A longer source copies nothing and the result is 0. It
  never throws for length, which matches .NET's `TryCopyTo`.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its
value for each kernel:
- CoreLib's shape, with and without an extension;
- a destination that is too short (false, nothing copied);
- an exact fit;
- the whole frame span as the destination;
- `CopyTo` into a slice, and its `ArgumentException` when the source does not fit;
- overlapping source and destination in one buffer, forward and backward, which copy as if through a temporary,
  and an overlapping source that does not fit, which returns false and leaves the buffer unchanged;
- a `char[]` destination.
