# Stage 511 · Ascii change case

Run `npm run demo -- stage-511-ascii-change-case` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads `artifacts/StandardWasm.Compiler.wasm`
from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

Ordinal-ignore-case string hashing reaches `System.Text.Ascii.ToUpper` and `ToLower` over char spans, through
`TextInfo.ChangeCaseCommon`. `ConcurrentDictionary<TKey, TValue>` and `StringComparer.OrdinalIgnoreCase` both
use that hashing. CoreLib's bodies reinterpret both spans as bytes to test for overlap
(`MemoryMarshal.AsBytes`) and then run pointer loops over pinned spans. Neither has a representation for
managed char arrays, so the calls stopped at -2 (#273).

A direct call to `Ascii.ToUpper`/`ToLower(ReadOnlySpan<char>, Span<char>, out int)` or
`ToUpperInPlace`/`ToLowerInPlace(Span<char>, out int)` becomes the `AsciiChangeCase` record (622). It gives
`Ascii.ChangeCase`'s exact results:

- A non-empty source and destination that overlap throw `InvalidOperationException` before anything is
  written. The call goes to CoreLib's own `ThrowHelper.ThrowInvalidOperationException` with
  `ExceptionResource.InvalidOperation_SpanOverlappedOperation`, read from metadata, so the type and message
  match. Empty spans never overlap.
- Up to `min(source.Length, destination.Length)` units convert in order while they are ASCII. Only `a`–`z`
  or `A`–`Z` change. Nothing past the converted prefix is written, as on the CLR's vectorized path.
- `charsWritten` is the converted count. The status is `InvalidData` if a non-ASCII unit stopped the loop.
  Otherwise it is `DestinationTooSmall` if the source was longer, else `Done`. The in-place forms return
  `Done` or `InvalidData`.

Each case folds the status, the written count and the whole destination (including what lies past the
count) into one Int32:

- **UpperDone, LowerDone:** letters, digits, punctuation and the characters just outside `A`–`Z`/`a`–`z`.
- **UpperInvalidShort, UpperInvalidLong, LowerInvalidLong:** a non-ASCII unit stops the conversion, in short
  and vector-length inputs. `U+007F` is still ASCII.
- **UpperTooSmall, UpperTooSmallInvalid, LowerEmptyDestination, UpperEmptySource:** destination limits.
- **NativeDestination:** a `stackalloc` destination.
- **Overlapping, DisjointSlices, EmptyOverlap:** slices of one array.
- **UpperInPlace, LowerInPlaceDone:** the in-place forms.

All fifteen results match the CLR.
