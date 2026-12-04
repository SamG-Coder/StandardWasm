# Stage 843 · Encoding.GetString(ReadOnlySpan<byte>)

Run `npm run demo -- stage-843-encoding-span-decode` on Windows with the .NET 10 SDK, the x86 runtime, Node and Microsoft
Edge.

ResourceManager decodes resource strings with `Encoding.GetString(ReadOnlySpan<byte>)`, through BinaryReader.ReadString and
ResourceReader.AllocateStringForNameIndex. That method trapped at @IL_0006 (#232, Stage 840's stop). Its body is
`fixed (byte* p = &MemoryMarshal.GetNonNullPinnableReference(bytes)) return String.CreateStringFromEncoding(p, bytes.Length,
this);`. CreateStringFromEncoding then decodes into a fresh string through `fixed (char* c = &s._firstChar)` and
`Encoding.GetChars`.

Two pins now compile exactly:
- **The input pin** is a read-only copy ([decision 0222 amendment](../../docs/decisions/0222-span-reader-structs.md)).
  CreateStringFromEncoding is allowlisted as an input that only reads its bytes, so the span is copied to a shadow-stack
  block and freed without a copy-back.
- **The output pin** is [decision 0111](../../docs/decisions/0111-fresh-string-pins.md)'s new shape C. The fresh string's
  characters are pinned through `_firstChar`, written by GetChars and copied back into the returned string.

[Fixture](Fixture/Kernels.cs) kernels decode Latin1 and UTF-16 from array-owned spans and compare a hash of each string with
the x86 CLR in Node and Edge: a slice, an odd offset, empty views (string.Empty itself) and a stackalloc buffer.

ASCII and UTF-8 have their own next stops: `Ascii.WidenAsciiToUtf16` (a Vector128 path) and
`Utf8Utility.GetPointerToFirstInvalidByte`.
