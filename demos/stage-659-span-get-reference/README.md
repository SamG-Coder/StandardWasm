# Stage 659 · `MemoryMarshal.GetReference`

Run `npm run demo -- stage-659-span-get-reference` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime
and Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

`MemoryMarshal.GetReference(span)` is `ldarga.s 0; ldfld _reference; ret`, a reference to the span's first
element. CoreLib's span helpers use it everywhere. Its body was a located -2 at IL_0000 [CoreLib 31676,
G1's span-internal `ldarga` on #232]. TaiwanCalendar's initialization reaches it once ICU is available
(Stage 658).

On a primitive span (`char`, `byte`, `int`), the `ldfld _reference` now gives the element location that
`span[0]` would, without the bounds check. The CLR may form the reference of an empty span; only
dereferencing it is undefined. A default span gives a null reference. A native view (stackalloc) gives its
byte address.

`Unsafe.Add` from such a native location used to move by elements, not bytes. The `char` form also failed
on the null owner, and the `int` form read the wrong element without any error. Both now move a native
location by the element size, as the CLR's pointer arithmetic does; managed locations still move by
elements.

The fixture is an ordinary net10.0 library that reads and writes through `GetReference` and
`Unsafe.Add` from it:

- **CharArray:** `Span<char>` over a `char[]` slice; the write is seen in the array.
- **StringChars:** a `ReadOnlySpan<char>` over a string.
- **StackChars, Ints:** `stackalloc` `char` and `int` spans (native views).
- **Bytes:** a byte-array slice, read only. Writes through a `ref byte` local are a separate gap.
- **ReadOnlyInts:** a `ReadOnlySpan<int>`.
- **EmptySlice:** the one-past-the-end reference of an empty slice, moved back one element.

- **CharArrayRanges, IntArrayRanges:** `Span<char>(char[], int, int)` (through `MemoryExtensions.AsSpan(T[],
  int, int)`, CoreLib 6636, a startup trap on G4's list) and `ReadOnlySpan<int>(int[], int, int)`. They use
  the ranged array constructor of decisions 0211 and 0213 (`ValueArrayRangeSpan`), now also for `char` and
  `Int32` spans: the whole-array view, sliced with the CLR's range checks.

- **Bools:** `GetReference<bool>`, a startup trap at its `ret` (G4's list). `Span<bool>` shares the byte span
  representation, but `ref bool` is a `BooleanLocation` over the same byte cell. The lowering gives that type
  when the method's type argument is `bool`.

- **ArrayTails:** `MemoryExtensions.AsSpan<T>(T[], int start)` over `byte`, `char`, `int` and `bool` arrays, a
  startup trap at CoreLib 6495 (G4's list). Its body builds the span from
  `ref Unsafe.Add(ref GetArrayDataReference(array), start)`, which has no representation here. Calls to it
  are lowered (`ArrayTailSpan`) to the whole-array view sliced from `start`. That matches the body: a null
  array admits only `start == 0`, and a `start` past the end throws `ArgumentOutOfRangeException`.

- **SpansFromReferences:** `Span<T>(ref T, int)` through `MemoryMarshal.CreateSpan` and `CreateReadOnlySpan`
  (CoreLib 31681/31682; also `StringBuilder.AppendWithExpansion` and `get_RemainingCurrentChunk`, startup traps
  on G4's list). A location is (owner, element index) or, for a native view, (null, byte address); the span
  takes the same pair with the length (`LocationAsSpan`). The verifier admits only a location over the span's
  own cells: char, byte/bool or Int32, and string data only for a read-only char span. The case covers
  `char` and `int` array elements, string data, and an element of a `stackalloc` (native) view, and writes
  through the new spans reach the storage. Byte spans from a `ref byte` argument are left out, because a
  `ref byte` parameter is typed as read-only static data here, a separate gap.

All twelve match the x86 CLR in Edge.

**CountedDigits** reaches `FormattingHelpers.CountDigits(ulong)` [CoreLib 15651, a startup trap at IL_000e]
through `ulong.TryFormat`. Two things now compile there. First, its byte table is indexed with
`(int)UInt64.Log2(value)`; a conversion after a static value call can't replace the span, so it's accepted as
an index argument. Second, `GetReference` over its static `ReadOnlySpan<ulong>` gives an `Int64Location` that
`Unsafe.Add` and `ldind.i8` read. The case then passes `Number.TryUInt64ToDecStr` [6969, IL_0022], whose `char*` pin of
the span's reference Stage 808 lowers, and stops in `Number.FormatFixed` [7028, IL_0098], part of the `Number` formatting work.

**SpansToArrays:** `Span<T>.ToArray()` on char, byte/bool and Int32 spans (`SpanToArray`) makes a fresh array of
the span's length and copies each element the way `span[i]` reads it. That works for a native (stackalloc)
owner and for a managed one, and a default span gives an empty array.
`UTF8EncodingSealed.GetBytesForSmallInput` [CoreLib 19464, IL_003a] copies its stackalloc'd byte buffer this
way; it's `Encoding.UTF8.GetBytes(string)`'s next stop (G1b's Stage 678). The case copies a `stackalloc`
byte slice, a string's characters, an `int[]` slice and a default span, and it matches the x86 CLR in Edge.

**CharacterMoves:** a `Buffer.Memmove<char>` that `FreshStringMoves` doesn't take (its destination isn't a string
the method allocated) used to reach `SpanHelpers.Memmove(ref byte, ref byte, nuint)`, whose Block64 copies
have no representation. That's the first startup trap on G4's list [CoreLib 7869]. It now becomes
`CharacterMove`, which copies unit by unit through the native-or-managed character location read and write.
It copies backward when the destination lies after the source in the same storage, as memmove does. The
case covers `string.ToCharArray()`, `ToCharArray(6, 5)` and `string.CopyTo` into a `char[]`. A strict build
stops at `string.CopyTo`'s argument check [13365, IL_0001]; a trapping build matches the x86 CLR in Edge
without reaching a trap.
