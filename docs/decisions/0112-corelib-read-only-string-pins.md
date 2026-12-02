# 0112 · CoreLib read-only string pins

Status: proposed in #273 (Claude, lane B of #329), at the coordinator's direction.

Decision 0077 pins a string by copying its UTF-16 units to the frame's shadow stack. Writes through
the pointer change the copy, which C# leaves undefined. Decision 0111 showed that CoreLib does write
through pins on purpose, into strings it has just allocated, so in CoreLib every other pinned
`char&` kept a -2 diagnostic. The largest WinForms census blocker (814 methods) was one of them:
`TextInfo.ToLowerAsciiInvariant`, whose `fixed (char* pSource = s)` only ever reads.

## Rule

`ReadOnlyStringPins` lowers CoreLib's direct `String.GetPinnableReference()` or `GetRawStringData()`
call to decision 0077's `PinString` copy only when the records prove the pin read-only:

- the call's result is stored to a pinned `char&` local P, the only pin site of P;
- P is read once, as `ldloc P; conv.u; stloc p`, and otherwise only cleared (`ldc.i4.0; conv.u; stloc P`);
- p has exactly that one store (Roslyn's null branch reaches the same store with address 0), and is never
  address-taken;
- every read of p feeds an indirect load: `ldloc p; ldind`, `ldloc p; ldc k; add; ldind`, or
  `ldloc p; ldloc i; [conv.i]; [ldc k; mul]; add; ldind`;
- the method has no exception clauses.

So the pointer is never written through, stored elsewhere, advanced, or passed to a call. A copy taken
at the pin then gives the same values as the CLR's direct reads, because the source string is not
mutated while pinned: a fresh string is the only one CoreLib writes, and decision 0111 handles those.
Everything else keeps the call and its located -2. This includes pointers passed to helpers such as
`Encoding.GetByteCountCommon(char*, int)`, and pointers advanced in a loop, as in
`PathInternal.EqualStartingCharacterCount`.

## Companion lowerings

`ToLowerAsciiInvariant` needed two more CoreLib pieces before it ran end to end:

- `MemoryExtensions.IndexOfAnyInRange<char>(span, low, high)` joins the `FindCharacterInSpan` search
  as the `InRange` mode: unsigned `low <= c && c <= high`, so an empty range never matches.
- `String.FastAllocateString(nint)` (and Mono's `int` form) becomes the existing `AllocateString`
  record wherever it remains in CoreLib (`CoreStringAllocation`). This runs after every pass that
  recognizes the call. CoreCLR's managed wrapper reaches `TypeHandle.TypeHandleOf<string>()`, which
  has no Wasm GC representation. The record allocates the same zero-filled string. A negative length,
  which no CoreLib caller passes, traps in `array.new_default` instead of raising the CLR's exception.

Stage 462 compiles the CoreCLR x86 CoreLib's own `ToLowerAsciiInvariant` and compares nine inputs
with the CLR in Node and Edge. It also checks that `EqualStartingCharacterCount` stays a located -2.
