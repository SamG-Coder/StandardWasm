# Milestone: the unchanged WinForms app compiles

Tracking: #329 (lanes) and #232 (build stops). Branch: `claude/329-milestone-winforms-compiles`, one PR.

## Done when

- The native trapping build of `WinFormsReference.Program::Main` (`npm run winforms:traps`) produces a module, with no build stop (-1 or -6).
- That module loads in Edge.
- Verify, the self-compile fixed point and the key stages still pass.

## How lanes work

Every lane commits to this one branch, each from its own worktree:

1. Pull before pushing: `git pull --no-rebase origin claude/329-milestone-winforms-compiles`.
2. Rebuild, then run your stages under the slot limiter.
3. Push. Never force-push.

Make small commits, one fix each, and add an ordinary C# library stage for every new capability.

The coordinator checks the branch head about every 30 minutes (build, Verify, key stages) and reverts a commit that breaks it.

## Progress

| Commit | Lane | Stop or sites cleared |
|---|---|---|
| da7c60fc | A | Stage 627: identity-compare coverage for #606 (no new stop). The head then built in 138 s with 429 traps and stopped at -1 at [System.Private.CoreLib, MethodDef 2598, IL 0x35], value-type newobj |
| 22486a6f | G1 | Stage 652: `MemoryExtensions.Contains`/`ContainsAny` on char spans lowered at the call site, clearing [CoreLib 6509, IL 0x40] (`Unsafe.As<char, short>` in the generic body; #593's FrameworkName path). FrameworkName and `Split` then stop at G1b's [CoreLib 15178, IL 0x3b] |
| 1666e9e4 | G (Claude) | `ProbabilisticWithAsciiCharSearchValues<T>::.ctor` @0x2B `stfld _map` plus the 3 `ldflda _map` sites: a `ReadOnlySpan<char>*` field now has a null-only layout. MemoryStream, UnmanagedMemoryStream and SearchValues move on to `Ordinal.EqualsIgnoreCase_Scalar` @0x0E (`Unsafe.AddByteOffset`, lane A). Stage 557; 470 and 641 updated. |
| 117d5e4e | G1b | Stage 650: direct `Int64`/`UInt64` instance calls use the managed Int64 cell as `this` (as Stage 250 does for Int32), clearing [CoreLib `JapaneseCalendar::CompareEraRanges`, IL 0x0c] (`ldflda EraInfo::ticks; call Int64::CompareTo`) |
| 4fec7b47 | G4 (Claude) | #590: with CoreLib bundled, `newobj Argument*/InvalidCast; throw` stays an ordinary managed throw, so a bound handler gets the object (Stage 155 passes again; Stage 222). The WinForms census verdicts are unchanged, before and after. |
| 9bc5bd76 | G1 | Stage 647: ranged span constructor `ReadOnlySpan<string>`/`Span<T>(T[], int, int)` (newobj and in-place), clearing the -1 build stop at [CoreLib 2598, IL 0x35] (`String.JoinCore`). JoinCore then stops at a located -2 [CoreLib 2608, IL 0xe5], `ref Unsafe.Add(ref result._firstChar, n)` |
| 03cf81d5 | G4 (Claude) | #603: Stage 475 re-records MarshalBstr's first stop at [CoreLib 14333 IL 0x0E] (`Ordinal.EqualsIgnoreCase_Scalar`, lane A). Test-only. |
| 831a6ac1 | G (Claude) | `Buffer.BlockCopy` calls from `MemoryStream::Write` @185, `MemoryStream::Read` @93 and `FieldMetadata::Encode` @211: lowered on byte arrays like `Array.Copy`, in BlockCopy's check order. Stage 653. |
| 3da3e41c | C3b | Stage 635: `float&`/`double&` managed locations (projected value-type fields, address-taken float locals, `ldind`/`stind.r4`/`.r8`), clearing System.Drawing `NumericsExtensions::Translate` @1 and `Graphics::GetContextInfo` @132 (discovery build). The plain trap build stop is unchanged. |
| 15cc22d0 | C2 (Claude) | Stage 660: a pinned `ref`/`in`/`out` blittable struct (`fixed (T* p = &value)` in LibraryImport and CsWin32 stubs) is lent to one P/Invoke as a written-back shadow-stack copy of exactly one T (decision 0186 struct amendment, record 780). Root of 24 C2 sites (`stloc.0/1/2/s` at the pin: `Interop.User32.GetMessageW`/`DispatchMessageW`/`TranslateMessage`/`RegisterClassW`, `PInvokeCore.GetClientRect`/`GetWindowRect`/`MapWindowPoints`/`GetIconInfo`, `PInvoke.GetCursorPos`/`InitCommonControlsEx`/`SetScrollInfo`/`ImageList_GetImageInfo`, ...) |
| f6b8a70f | C2 (Claude) | Stage 660: thunk-mode pins (character, scalar, struct) also accept CsWin32's `SetLastError = true` wrapper around its local extern function, which most CsWin32 friendly overloads call (`GetClientRect`, `GetWindowRect`, `GetCursorPos`, `GetIconInfo`). Verify's `TypedPointerCases` crashes in its own setup since main `c1952c58` (reported on #614, not from this change) |
| 4d127f81 | C3b | Stage 636: `IntPtr[]`/`UIntPtr[]` element addresses (`NativeIntLocation`), `ref UIntPtr` parameters and an exact `Interlocked.CompareExchange(ref IntPtr, …)` body, clearing `ScreenDcCache::Acquire` @11 and `::Release` @29 (discovery build). |
| 33f22ecb | compiler-structure (Claude) | Stage 670: `constrained. T callvirt M` with a reference T and no arguments, when the receiver address is not the straight-line `ldarga` form (a `ref T` parameter, or an address kept across a branch), is dereferenced and called as an ordinary callvirt (ECMA-335 III.2.1). Clears `OwnedObjectExtensions::IsOwnerHandleCreated` @43; `ObjectEqualityComparer`1::GetHashCode` moves from the `constrained.` @37 to C2's root `Object.GetHashCode` dispatch @43. (Committed as Stage 660, renumbered after C2's Stage 660.) |
| 0242c2f1 | G1 | Stage 656: `ldloca x; initobj T` on a primitive local folds to a typed zero store (`default(T)` over byte/bool/char/short/double/nint), clearing the 7 `ldloca.s` sites in SpanHelpers Contains/IndexOf/Replace, ThrowHelper.IfNullAndNullsAreIllegalThenThrow, AsyncLocal`1 ×2 and Vector64.Equals |
| 14298d0f | G1 | Stage 657: closed Int32/UInt32 `ldobj`/`stobj` lowered to `ldind.i4`/`stind.i4`, fixing the run-time `illegal cast` in `ValueListBuilder<int>.Append` over a stackalloc span (`"a,b".Split(',')`, reported by G1b) |
