# 0164 · By-value structs in native imports

Status: proposed by lane C2 of #329. Stage 515 covers it. It extends decision 0083 (typed native
imports), decision 0107 (one-word values), decision 0071 (native struct layouts) and decision 0137
(unrepresented explicit members).

## Problem

A native thunk lowered scalars, pointers and one-word wrappers (decision 0107). Any other value type
passed by value was a located -2. Lane E's census found WinForms'
`UiaRaiseAutomationPropertyChangedEvent(IRawElementProviderSimple*, UIA_PROPERTY_ID, VARIANT, VARIANT)`
among them. WinForms also passes a `POINT` by value to `WindowFromPoint` and `ChildWindowFromPointEx`.

## Decision

1. **Words of the native bytes.** On x86, stdcall and cdecl copy a by-value struct's bytes onto the
   argument stack in 4-byte slots. A by-value struct parameter therefore crosses as `ceil(size / 4)`
   i32 import parameters, where word k holds bytes 4k..4k+3, little-endian. The size and offsets are
   decision 0071's, which reproduce the x86 CLR's. `NativeValueWords` builds each word from the managed
   aggregate's fields: a 1- or 2-byte field is masked and shifted into place, a `float` or `double` is
   reinterpreted, and an 8-byte field fills two words. Padding is zero, where the CLR leaves whatever
   bytes the copy held. Nothing passes through linear memory.
2. **Only values the CLR copies unchanged.** The P/Invoke marshaller rewrites a struct with a `bool`
   field (a 4-byte `BOOL`) or a `char` field (an ANSI byte), so those stay -2 at any depth. CoreLib's
   own structs also stay -2, because its QCall handle structs address managed references, the same rule
   as decision 0107. So do `Pack`/`Size` and auto layouts (decision 0071), structs over 64 bytes, and
   by-value struct *results*, which the x86 ABI returns through EDX:EAX or a hidden buffer.
3. **Explicit layouts.** An explicit value with no represented member (decision 0137: every member is a
   nested struct, a native integer or a `bool`) has exactly one managed value, all zeros, because every
   managed write to its members is diagnosed. It crosses as zero words of its native size. CsWin32's
   `VARIANT` is a sequential wrapper around such a union (`{ _Anonymous_e__Struct, DECIMAL }`), so a
   `VARIANT` crosses as four zero words, which is `VT_EMPTY`. A non-empty `VARIANT` is diagnosed where
   its `vt` is written, before it can reach a thunk. An explicit value whose members are represented
   in explicit slots stays -2, because this step does not read the slots back.
4. **Explicit extent without a declared Size.** Decision 0105 measured an explicit layout only from a
   declared `Size`. Without one, the CLR rounds the field reach up to the layout's alignment, which is at
   most 8. A reach that is already a multiple of 8 is the size under any such rounding, so it is now
   measured. CsWin32's `VARIANT` union has a reach of 16, and the x86 CLR's `sizeof(VARIANT)` is 16
   (Stage 515). Any other undeclared extent stays -2.
5. **Word-view plans.** The layout lives in the `NativeAggregatePlans` table under the key
   `type | NativeAggregates.WordView`, so a load or store looked up by type never gets the zero-valued
   explicit plan. That plan holds only in the managed-to-native direction. `BranchWasm`'s `CallNative`
   finds the word view by the parameter's type.

## Semantics that differ from the CLR

- Padding bytes inside or after a by-value struct are zero. On the CLR they are whatever the copy held,
  and a callee that reads them is undefined there.

## Host

Host entries receive the words in order. Stage 515 adds `user32!PtInRect`, and `oleaut32!VarR8FromCy`
and `VarCyCmp` (two words per CY), as pure functions. The UIAutomationCore entry of decision 0157
receives four words per `VARIANT` and doesn't read them.

## Not covered

- Reading a `VARIANT`'s contents. That needs explicit slots for nested members (decision 0137
  follow-up), and then the represented-slot case of item 3.
- `WindowFromPoint` and `ChildWindowFromPointEx` now lower. The host doesn't implement them yet.
- Taking the address of a `double` local (`&result` with `ldloca; conv.u`) is still a caller-side -2:
  native frame cells hold int, long, native-int and reference locals only. Stage 515 receives its
  doubles through a struct pointer instead.
