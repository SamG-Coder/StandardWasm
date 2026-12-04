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
  - The exact `<allocation>; dup; dup; brtrue; pop; ldc.i4.0; conv.u; br` prefix, a single unpin,
    and no return while the string is pinned. After the unpin, the string is back on the stack for
    whatever follows (CoreLib returns it).
  - The stack copies are dropped, and the unpin returns a new `String` wrapper over the same
    written array (`WrapStringChars`). The original wrapper never escaped, so the two can't be
    told apart.
  - If such a method then fails to verify, it reports -2 at the pin, never -1.

**Fresh allocations recognized:**
- `FastAllocateString(nint)` (CoreCLR) and `FastAllocateString(int)` (Mono).
- In any library, `new string(char[])`, which copies into a new array. Its empty result may be the
  shared empty string, which has no characters to write back.

The pin call is `String.GetRawStringData()` or `String.GetPinnableReference()`, as a MethodDef or a
MemberRef. Methods with exception clauses are not rewritten.

**When the proof fails:**
- In CoreLib, the pinned `char&` keeps its existing -2 diagnostic. CoreLib writes are intentional, so
  they are never dropped silently.
- In other libraries, it keeps decision 0077's read-only copy. C# leaves writes through a pinned
  string undefined.

## Related changes

- **`RuntimeTypeHandle`:** the decision 0110 verification probe now also covers a runtime type handle
  descriptor where CoreLib's `RuntimeTypeHandle` struct is expected (`TypeHandle.TypeHandleOf`). That
  conversion is reported as -2, not -1.
- **`ReadOnlySpan<long>` (#273):** static tables are supported like the `int` tables (Stage 398).
  Span element reads also accept a post-incremented index local and an index produced by a static
  one-argument call.

## Verification and limits

Stage 399 compares the pinned write path with the x86 CLR in user code, with both shapes:
- loop writes
- writes made by a helper that receives the pointer
- `Length` while pinned
- nested pins
- an empty string
- reads after the unpin

No CoreLib formatter runs end to end yet, because the integer formatters' closure stops later:
- CoreCLR at `TypeHandle.TypeHandleOf`
- Mono at the unbound internal `FastAllocateString`
- `NumberBuffer`, which needs a native `Span<byte>`

Stage 362 records those stops.

## Amendment: shape C, the first character's field address (lane A, Stage 843)

`String.CreateStringFromEncoding` decodes into a new string through the field address of its first character:

    call FastAllocateString; dup; ldflda String::_firstChar; stloc P; ldloc P; conv.u; stloc p;
    ... callvirt Encoding.GetChars(byte*, int, char*, int) ...; ldc.i4.0; conv.u; stloc P; ret

FastAllocateString never returns null, so there is no null test. As in shape B:
- the `dup` becomes `StringChars` and the field address a Nop;
- `ldloc P; conv.u` becomes `PinArray`, a native copy;
- the single unpin copies the block back and rewraps the same array as the string left on the stack.

The proof is shape B's: a fresh allocation, one unpin, and no return while pinned. `GetChars` writes only through the pointer,
into the copy that the unpin copies back, and nothing else can reach the fresh string.
[Stage 843](../../demos/stage-843-encoding-span-decode/README.md) covers it through `Encoding.GetString(ReadOnlySpan<byte>)`.
