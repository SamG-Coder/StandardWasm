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
- every read of p feeds an indirect load through a value-only offset. A stack simulation allows loads
  of other locals, constants, conversions, add, subtract, multiply, `dup` and stores to other locals
  (an index post-increment, `p[i++]`), and proves that p itself is consumed only by the final `add`
  before the `ldind`;
- the method has no exception clauses.

Roslyn reuses one pinned slot for consecutive `fixed` blocks of the same type, so P may have several pin
sites. Each needs its own pointer local, and they are proved and lowered together.

## Span pins

The same proof applies to `fixed (char* p = &MemoryMarshal.GetReference(span))` over a char span, in any
library. `Number.NumberToStringFormat` pins its format this way. The pin becomes `PinCharacterSpan`
(record 474), [span] -> [address]:

- a default view gives 0;
- a native view (a null owner over linear memory) gives its own address, as NativeSpanPins
  does;
- a managed view's characters are copied into a fresh shadow-stack block, starting at the view's offset,
  plus one zero unit, so an empty view gets a non-null address. The copy is never written back.

A pin whose pointer is written through, compared, advanced or passed on keeps its located -2. Stage 463
covers string, slice, `stackalloc`, shared-slot, default and empty views against the CLR, and a write
through the pin as the negative case.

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

## ICU inputs

A read-only pin's pointer may also pass directly into a `const UChar*` input of a
`System.Globalization.Native` entry. CoreLib's `CompareInfo.IcuStartsWith` pins its source and prefix
and hands both to `GlobalizationNative_StartsWith`. The rule follows the coordinator's conditions on #273:

- **Keyed by platform identity.** The call target's ImplMap module must be `libSystem.Globalization.Native`
  (CoreLib) or `System.Globalization.Native`, and the entry and argument index must be on this list. The
  managed method name is never used. A CoreLib `LibraryImport` wrapper is accepted only when it loads
  arguments 0..n-1 in order, calls such an entry once and then only converts the result.
- **Only `const UChar*` inputs that the PAL reads,** in .NET 10.0.10's `pal_collation.h`:

  | Entry | Arguments | Header lines |
  | --- | --- | --- |
  | `GlobalizationNative_CompareString` | `lpStr1` (1), `lpStr2` (3) | 23-28 |
  | `GlobalizationNative_IndexOf` | `lpTarget` (1), `lpSource` (3) | 30-36 |
  | `GlobalizationNative_LastIndexOf` | `lpTarget` (1), `lpSource` (3) | 38-44 |
  | `GlobalizationNative_StartsWith` | `lpTarget` (1), `lpSource` (3) | 46-52 |
  | `GlobalizationNative_EndsWith` | `lpTarget` (1), `lpSource` (3) | 54-60 |
  | `GlobalizationNative_GetSortKey` | `lpStr` (1) | 62-67 |
  | `kernel32.dll!CompareStringEx` | `lpLocaleName` (0), `lpString1` (2), `lpString2` (4) | `winnls.h` `LPCWSTR`/`LPCWCH` |

  `pal_collation.c` only reads these through `ucol_strcoll`, `ucol_getSortKey`, collation element iterators and
  `usearch`. The search paths keep a `UStringSearch` in the sort handle's cache after the call, still pointing at
  the caller's buffers. Each later use first re-points it with `usearch_setText`/`usearch_setPattern`, so a
  stale pointer is never read. The CLR's own pins have the same lifetime.
- **Direct flow only.** A stack simulation from `ldloc p` allows argument expressions (loads, constants,
  conversions, field reads, span lengths and calls above the pointer) until the call that consumes `p`.
  Nothing may duplicate, store, advance or combine `p`. That load is then the pointer's only use, before or
  after the call. The rule is conservative: two loads on exclusive branches (`c ? IndexOf(p) : LastIndexOf(p)`)
  are rejected too.
- **The NLS path.** `CompareInfo.NlsCompareString` passes its locale name and both strings to
  `kernel32.dll!CompareStringEx`. Its `const` inputs only allow reads and are not retained after the call.
  The approved key is the exact module, entry and argument index; the lengths, flags and reserved arguments
  are excluded. The locale name's pin address stays on the stack (`ldloc P; conv.u`, consumed directly as
  argument 0) instead of going through a pointer local. That form is accepted under the same direct-flow,
  single-use rule. The browser host leaves `CompareStringEx` unregistered, so the NLS path compiles and
  raises a located `EntryPointNotFoundException` if it is ever forced.
- **Outputs stay -2:** `pMatchedLength`, `GetSortKey`'s `sortKey`, and every casing or normalization
  destination.

Stage 466 runs `StartsWith`, `EndsWith`, `IndexOf`, `LastIndexOf` and `CompareString` through these pins in
Edge, over the ICU sidecar, and on the Windows x86 CLR. The cases include empty spans, a string slice and
`stackalloc` views.

## Amendment: guarded user32 text inputs (lane C2, #329, Stage 674)

WinForms' `PInvoke.DrawTextEx(HDC, ReadOnlySpan<char>, RECT*, DRAW_TEXT_FORMAT, DRAWTEXTPARAMS*)` (System.Windows.Forms.Primitives)
is on the startup path. It pins its text with `fixed (char* p = text)` and passes it through CsWin32's `PWSTR` to
`USER32.dll!DrawTextExW`. Three additions make this a proved read-only pin:

- **Span pin source.** `ldarga/ldloca S; call ReadOnlySpan<char>::GetPinnableReference(); stloc P` becomes
  `ldarg/ldloc S; PinCharacterSpan`. The address only names the descriptor that the call reads at that point.
  `GetPinnableReference` returns a null reference for an empty span. The pin carries `NullWhenEmpty`, so an empty
  view pins to address 0 whatever its storage. `MemoryMarshal.GetReference`'s pins keep their one-unit copy.
- **Pointer-word wraps.** The pointer may pass through one conversion that matches CsWin32's exact bodies. That is
  `static W op_Implicit(char*)` as `ldarg.0; newobj W::.ctor(char*); ret`, whose constructor is
  `ldarg.0; ldarg.1; stfld F; ret`, with `F` being `W`'s only instance field, a `char*`. Decision 0107 passes `W` to a
  P/Invoke as that same address word, so the wrap neither keeps nor writes the pointer.
- **A guarded input.** `DrawTextExW`'s `lpchText` (argument 1) is read and not retained, except under
  `DT_MODIFYSTRING` (0x10000). With that flag the API writes the displayed text back into the buffer (`winuser.h`;
  the browser GDI host implements the write). The allowlist entry therefore names the flag argument (4) and bit
  (16). The proof accepts the input only when the flag argument is pushed by one of two forms:
  - a constant without the bit;
  - `ldarg` of a parameter that the method never stores or takes the address of, so the parameter holds the same
    value at the pin as at the call. The pin records that parameter.

  On a managed view (a string's or array's characters), the pin tests the bit before copying. If the bit is set
  it traps (`unreachable`), because the CLR would have written the owner and a read-only copy cannot publish that
  write. A native view is pinned at its own address, so DT_MODIFYSTRING's write lands where the CLR's does and
  needs no guard. A guard is proved for one pointer use, so it applies only when the method has one pin site.

Stage 674 compares a WinForms-shaped wrapper with the x86 CLR on the GDI host. It covers spans over strings, slices
and arrays, DT_CALCRECT, an ellipsis without DT_MODIFYSTRING, and DT_MODIFYSTRING on a
`stackalloc` view. DT_MODIFYSTRING on an array-backed span is the expected trap.
