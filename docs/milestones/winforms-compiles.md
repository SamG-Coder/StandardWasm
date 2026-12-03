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
| cd087957 | C2 (Claude) | Stage 661: a closed generic method's `!!N& pinned` takes its argument's pin kind (char: the read-only span pin; int/uint/long/ulong/nint: the scalar P/Invoke lend). Clears the method-level traps of `Number.TryStringToNumber`, `Number.FormatFixed` and CsWin32's `SystemParametersInfo<T>` (C2's "export ABI" group); byte and value-type arguments keep the -2 |
| 33f22ecb | compiler-structure (Claude) | Stage 670: `constrained. T callvirt M` with a reference T and no arguments, when the receiver address is not the straight-line `ldarga` form (a `ref T` parameter, or an address kept across a branch), is dereferenced and called as an ordinary callvirt (ECMA-335 III.2.1). Clears `OwnedObjectExtensions::IsOwnerHandleCreated` @43; `ObjectEqualityComparer`1::GetHashCode` moves from the `constrained.` @37 to C2's root `Object.GetHashCode` dispatch @43. (Committed as Stage 660, renumbered after C2's Stage 660.) |
| 0242c2f1 | G1 | Stage 656: `ldloca x; initobj T` on a primitive local folds to a typed zero store (`default(T)` over byte/bool/char/short/double/nint), clearing the 7 `ldloca.s` sites in SpanHelpers Contains/IndexOf/Replace, ThrowHelper.IfNullAndNullsAreIllegalThenThrow, AsyncLocal`1 ×2 and Vector64.Equals |
| 14298d0f | G1 | Stage 657: closed Int32/UInt32 `ldobj`/`stobj` lowered to `ldind.i4`/`stind.i4`, fixing the run-time `illegal cast` in `ValueListBuilder<int>.Append` over a stackalloc span (`"a,b".Split(',')`, reported by G1b) |
| ee280da1 | A | -2 at [module]: the class layout registry was full at 4096 (WinForms needs 8589). Decision 0214 raises it to 12288 |
| 4f5cc36a | A | -2 at [module]: GetGenericArguments of a List<Assembly>-style descriptor failed the module (Stage 630). Next: located -2 at [System.Private.CoreLib, MethodDef 9368, IL 0x0C], virtual Type::get_FullName (receiver not proven exact), after 462 traps |
| d8be9836 | C3b | Stage 637: decision 0158's native-frame borrow also lends a struct local to a plain field getter (`ldarg.0; ldfld F; ret`) after `&local` went to native code, clearing `Form::UpdateWindowState` @54 and `ContainerControl::GetFontAutoScaleDimensions` @169 (now @18, a receiver-address call). |
| db67034f | compiler-structure (Claude) | Stage 671: `constrained. long/ulong callvirt` (Object's Equals/GetHashCode/ToString, `IComparable<T>.CompareTo`, `IEquatable<T>.Equals`) passes the receiver as Stage 650's `Int64Location` cell to CoreLib's own override, checked with G1b's `DirectReceiver`. Covers the long instantiations of `GenericEqualityComparer`1::Equals` @19, `GenericComparer`1::Compare` @19, `ThrowIfGreaterThan` @3 and Dictionary key hashing. Stage 431's Int64 kernel, formerly diagnosed, now matches the CLR. |
| 4bf586d9 | G1 | Stage 647: `String.JoinCore(ReadOnlySpan<char>, ReadOnlySpan<string?>)` lowered at its CoreLib call sites (JoinStringSpans), clearing [CoreLib 2608, IL 0xe5]; `string.Join` over strings runs to the CLR's value in Edge (trapping build) |
| a64f1a40 | G1b | Decision 0216 / Stage 655: the separator `ProbabilisticMap` in `String.MakeSeparatorListAny` is removed and its `Contains` lowered to the exact char-span search, clearing [CoreLib 15178, IL 0x3b] (`ProbabilisticMap..ctor`). `MemoryExtensions.Split`/`String.Split(string[])` then stop at `SpanHelpers.IndexOfChar` [7910, 0x01]; FrameworkName and `String.Split(char)` at `Ordinal.EqualsIgnoreCase_Scalar` [14333, 0x0e]. Stages 642/647/652 updated. |
| 7e92bdc2 | G4 (Claude) | #453 root `Object` slots: lane H's paused branch (decisions 0162/0163) merged in, with its Stage 505 renumbered to Stage 680. `Equals`/`GetHashCode` on `Object`-typed receivers now dispatch, with the identity hash from the host (`standardwasm:runtime/identityHash`) and `String.GetHashCode` as CoreLib's Marvin. Before this, every such site was a -2 in `LinkVirtualCalls`, and `Object.GetHashCode` stopped at `RuntimeHelpers.TryGetHashCode` (CoreLib 33043). This covers lane G's Hashtable, ListDictionary, SharedArrayPool, Delegate.op_Equality, ImageAnimator and BindingContext sites. G4 additions: a `Type` descriptor at those slots runs the root body, where lane H's rule raised an unlocated -2 at emission in every WinForms build. Trapped root sites keep the root and `String` arms. `StringHashSeed` moves off bit 60 (`NativeCharacterViews`). |
| c56bd032 | C3b | Stage 638: function pointer fields are one native word in native frame layouts, and field MemberRefs whose function pointer signatures carry tokens match structurally (was -6), clearing `NativeWindow/WindowClass::RegisterClass` @146 and @190. The plain trap build then stops at -1 [System.Windows.Forms 18069, IL 0x1e0] (`Form.WmClose` → `OnClosed`, virtual dispatch) after 388 traps. |
| fecf400f | A | -2 at [CoreLib 9368, IL 0x0C]: FullName name trap for List<Assembly> (Stage 632). **The trapping build produces a module**: 140,676,897 bytes, 687 traps, 252 s. Next: the module fails validation (function #449 return_call type error) |
| 93b1272a | compiler-structure (Claude) | Stage 672: `constrained. nint/nuint callvirt` GetHashCode/Equals(object)/`IEquatable<T>.Equals` pass the receiver as `NativeIntLocation` (CoreLib's IntPtr/UIntPtr bodies read `this` with `ldind.i`), via `DirectReceiver` (agreed with G1b). Covers `Dictionary<nuint, …>` key hashing. |
| 9c1113dd | C2 (Claude) | Stage 535: a P/Invoke pointee defined beside the P/Invoke is measured in the bundle (`GetWindowPlacement`/`SetWindowPlacement`'s `WINDOWPLACEMENT` holds Core's POINT/RECT), and a field store through a nested `ldflda` writes the native frame slot. Merged with G's Stage 638 function-pointer fields (same `WNDCLASSW.lpfnWndProc` fix) |
| 4bf7f009 | C2 (Claude) | Decision 0215, Stage 662: `LightThreadContext.FPushMessageLoop` @0x7E and `LocalModalMessageLoop`. The native-frame MSG is lent to `ref` callees inside the message loop when every pointer to it is transient (a P/Invoke, a SetLastError wrapper or a pointer-testing managed callee). Application.Run's pump no longer traps at the borrow. Combined with Stage 637's pure-getter borrows |
