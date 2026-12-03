# 0178 · Pointer parameters to value types from other assemblies

Status: proposed with Stage 535 (#329 lane E). Claude (lane E) wrote it on 2026-12-03. It extends
decision 0083 (typed native imports, step 2: raw pointers) and follows decision 0107's bundle
resolution of by-value TypeRefs. Lane E's #526 proposed it. Its `NativeThunks.Pointee` change landed
verbatim with #540 (decision 0165, lane C2), and this text, Stage 535 and the QCall cross-reference
in `tools/blocking-sites` were carried from #526 by lane C2.

## Problem

The WinForms blocker census (`docs/winforms-blocking-sites.md`) attributes 55 P/Invoke-target sites
and 139 reached methods to one rule in `NativeThunks.Pointee`. A pointer parameter whose pointee is a
value type from another assembly (a TypeRef) was always -2. WinForms declares its Win32 structs in
System.Private.Windows.Core (`RECT`, `POINT`, `SIZE`, GDI+ handles) and uses them from
System.Windows.Forms.Primitives and System.Private.Windows.GdiPlus, and CoreLib's `Guid` and
`NativeOverlapped` arrive through facades. `AdjustWindowRectEx(RECT*, …)`, the whole-program stop on
the launch path, is one of them.

## Decision

- The pointer still crosses as its address (an i32 on wasm32), unchanged, as decision 0083 step 2
  passes every raw pointer. Only the pointee's layout must be one the callee and the compiler agree on.
- A TypeRef pointee resolves through the bundle with `AssemblyBundle.ClassIdentity`, as decision 0107's
  by-value path does, and is measured in its defining assembly with `NativeValueLayouts.Measure`. A
  pointee that measures (sequential or explicit, blittable, default packing) is accepted.
- **Scope check.** CoreLib structs with a pointer-typed instance field stay -2. These are its QCall
  handle structs (`ObjectHandleOnStack`, `StringHandleOnStack`, `QCallTypeHandle`, `QCallModule`),
  which address managed references. This matches 0107's exclusion of CoreLib `void*` wrappers. CoreLib's
  plain values such as `Guid` and `NativeOverlapped` (IntPtr fields only) are accepted.
- **Still -2, located at the import:** TypeSpec pointees (generic instances), unresolved TypeRefs (the
  defining assembly isn't in the bundle), and any pointee `Measure` rejects: Pack/Size, auto layout,
  non-blittable or byref-like fields.

## Verification

Stage 535 declares `Rect` and `Counter` in a separate library and passes pointers to them, and to
`Guid`, to `AdjustWindowRectEx`, `QueryPerformanceCounter` and `CoCreateGuid`. All three cases match
the Windows x86 CLR in Edge through the production resource host.

The CoreLib exclusion has no fixture, for the same reason as 0107's: a library can't declare CoreLib's
internal QCall types.
