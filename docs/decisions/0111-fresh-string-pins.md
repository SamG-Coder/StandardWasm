# 0111 · Fresh-string pins

Status: proposed in #288 and #273 (Claude, lane B of #329). Approved in principle by the coordinator.

CoreLib builds many strings by allocating them with `String.FastAllocateString` and then writing
the characters through a pinned pointer: `fixed (char* p = result) { ... }`. Examples are every
integer formatter in `Number` (`UInt32ToDecStr`, `NegativeInt32ToDecStr`, the hex and binary
forms, and their 64- and 128-bit versions), `TextInfo.ToLowerAsciiInvariant` and
`ChangeCaseCommon`, `Convert.ToBase64String` and `Latin1Encoding.GetString`. Decision 0077
pins a string by copying it, and never writes the copy back, because C# leaves writes through a
pinned string undefined. These CoreLib writes are defined, so the copy has to be written back.

## Rule

A string returned by `FastAllocateString` in the same method has no other reference. Copying it
into native memory and writing the copy back into its `Chars` array at the unpin is exact. This is
the same reasoning decision 0105 uses for arrays, without that decision's cross-array alias proof,
because nothing else can reach this array. The pinned `char&` local becomes the string's `Chars`
array. Its `ldloc; conv.u` becomes decision 0105's `PinArray`, and its
`ldc.i4.0; conv.u; stloc` unpin becomes `UnpinByteSpan`, which copies back and frees. Exception
exits use the existing frame cleanup.

Two Roslyn shapes are accepted (`FreshStringPins`):

- **The string in a local:**
  - It is stored once, from `FastAllocateString`, and its address is never taken.
  - While pinned, it is read only for `Length`.
  - Before the pin, it is read only for the null test and the pin call itself.
  - No path leads from an unpin back to the pin.
- **The string on the evaluation stack:**
  - The exact `call FastAllocateString; dup; dup; brtrue; pop; ldc.i4.0; conv.u; br` prefix, and
    a single unpin followed by `ret`, with no return while the string is pinned.
  - The stack copies are dropped, and the unpin returns a new `String` wrapper over the same
    written array (`WrapStringChars`). The original wrapper never escaped, so the two can't be
    told apart.
  - If such a method then fails to verify, it reports -2 at the pin, never -1.

`FastAllocateString(nint)` (CoreCLR) and `FastAllocateString(int)` (Mono) are both recognized. The
pin call is `String.GetRawStringData()` or `String.GetPinnableReference()`. Any other pinned `char&`
keeps decision 0077's read-only copy or its existing diagnostic. Methods with exception clauses are
not rewritten.

## Related changes

- **`RuntimeTypeHandle`:** the decision 0110 verification probe now also covers a runtime type handle
  descriptor where CoreLib's `RuntimeTypeHandle` struct is expected (`TypeHandle.TypeHandleOf`). That
  conversion is reported as -2, not -1.
- **`ReadOnlySpan<long>` (#273):** static tables are supported like the `int` tables (Stage 398).
  Span element reads also accept a post-incremented index local and an index produced by a static
  one-argument call.

## Not covered yet

No CLR comparison of a fresh-string pin at runtime is possible yet. The integer formatters' closure
still stops later: CoreCLR at `TypeHandle.TypeHandleOf`, and Mono at the unbound internal
`FastAllocateString`. `NumberBuffer` also needs a native `Span<byte>`. Stage 362 records the moved
stops, and a runtime stage will follow once a formatter compiles end to end.
