# Milestone: the unchanged WinForms app runs in Edge

Follows `winforms-compiles.md`, merged in #614. Tracking: #329 (lanes) and #232 (stops and startup traps). Branch: `claude/329-milestone-winforms-runs`, one PR.

## Done when

The reference form (Stage 72) starts in headless Edge from the native trapping build (`npm run winforms:traps --collect-stops`, `?prebuilt` with ICU). It reaches `Application.Run` with the message loop idle and the form painted, with no trap or unhandled exception on that path. Verify, the self-compile and the key stages still pass.

## How lanes work

The same rules as the compile milestone:
- Commit small fixes to this branch from your own worktree. Pull with `--no-rebase` before pushing, and never force-push.
- Add a stage for each fix.
- Record each cleared startup row or Edge stop in the table below.

## Progress

| Commit | Lane | Startup row or Edge stop cleared |
|---|---|---|
| 706ce345 | C3b | Stage 663 red after Stage 691: `RejectComplement` (a complement filter) now compiles exactly. It is now `ComplementPredicate`, compared with the x86 CLR (13332). |
| c49d6907 | G1 | #616, Stage 677 (on the compiles branch, merged here): Unsafe.AsRef / same-location As / Add / Subtract / address comparisons lowered for any assembly's MemberRefs, which ran CoreLib's throwing placeholders |
| 86711f4e | G1 | #616, Stage 677: unlowered Unsafe placeholder bodies (AsPointer, As between locations, AreSame, ...) are located traps at IL 0, not run-time PlatformNotSupportedExceptions; Edge names the trap |
| 37602bcf | G4 (Claude) | Three -1 build stops became located -2s (Stage 684). TypeConverter 1147 IL 0x32 is a Type-class argument to a descriptor-bound dispatcher (the converse of DescriptorAsClass). SWF 18401 IL 0x12 is a descriptor/class Type store. System.Collections 495 IL 0x0C is `SortedList.GetEnumerator` returning a boxed struct as an interface. The native trapping build then ends at -2 [module] after 553 traps; that stop is not from these checks. |
| 744248ce | C2 (Claude) | Stage 760 (renumbered from a duplicate 668): `BufferedGraphicsContext.CreateCompatibleDIB` @26 (`sizeof BITMAPINFO`). Native layouts now measure generic value fields (`VariableLengthInlineArray<RGBQUAD>`) |
| aa73bccc | C2 (Claude) | Stage 674: `PInvoke.DrawTextEx` @0x0D (Primitives row 22). A `ReadOnlySpan<char>` pin passes through `PWSTR` to `DrawTextExW` as a read-only input guarded by DT_MODIFYSTRING (decision 0112 amendment). Startup census: 256 → 254 traps |
| 364861bf | C3b | Invalid module at `RegionScope::.ctor` (`struct.new` needs 2 args, got 1): lent constructor and native-frame cells now use the module's cell layout (decision 0106) rather than the frame's root tracking. |
| 0437767e | C2 (Claude) | Stage 761: `Icon.Initialize` (Drawing.Common row 883) at pc -1, its `ICONDIR` local (Pack = 2). Pack = n is accepted when every field is a primitive no wider than n (decision 0219). The method now stops at IL 0xF6 |
| cc3e2b46 | G1 | Stage 677: Unsafe.Add/Subtract<T>(ref T, nuint) over ushort and short locations (CoreLib 33651, reached by String.Replace and IndexOf(char) on G1b's run) |
| 1bb47a58 | C3b | TableLayout `SorterObjectArray.QuickSort` @136 (`ldelema LayoutInfo`, Stage 695): `ref T` into a T[] of a class. ldind.ref/stind.ref test the owner, and a body that lets such a location escape stays a located -2. |
| 46606c61 | G4 (Claude) | Generic-struct boxing (Stage 780, first pushed as 689). Boxed value types behind interfaces (List/HashSet enumerators, user structs; argument, return, fields, foreach) dispatch to their own methods on the boxed copy instead of `unreachable`. Clears `ToolStripPanelRowControlCollection.GetEnumerator`; Stage 755 kernels now match the CLR. WinForms trapping build: 30.9 MB, 958 traps (817 without, same head). |
| 4c6864d0 | G1b | Stage 668 (pair reads): CoreLib `Unsafe.As<char, byte>` feeding `ReadUnaligned<uint>` reads two UTF-16 units from a character location, so `Ordinal.EqualsIgnoreCase_Scalar` (OrdinalIgnoreCase compares) runs in Edge; it reached the located `Unsafe.As` trap [33647] before. |
| 98dd48db | C3b | CsWin32 `RegionScope(Rectangle)` ctor: its setter argument calls getters on `ldarga` (Stage 694 `SetterArgumentGetters`). |
| f4da0f08 | G1 | Stage 659: Span<T>(ref T, int) for char/byte/int spans (LocationAsSpan): MemoryMarshal.CreateSpan/CreateReadOnlySpan [CoreLib 31681/31682] and StringBuilder.AppendWithExpansion / get_RemainingCurrentChunk startup rows |
| 84901619 | A | Edge run's NotSupportedException (GCHandle.InternalAlloc via WeakReference<T> in Control..ctor): weak and resurrection-tracking GC handles, exact across GC.Collect (decision 0220, Stage 758) |
| 02f4044d | G1 | Stage 659: FormattingHelpers.CountDigits(ulong) startup row [CoreLib 15651 @14]: conv.i4 index argument and GetReference over ReadOnlySpan<ulong> |
| 88efd74b | compiler-structure (Claude) | Stage 689: `Font.CreateNativeFont` @78 (`ldflda _fontStyle; constrained. FontStyle; callvirt ToString`, #232 startup row 1990). Enum fields format through their address (`EnumFormatting.LowerField`), and `[Flags]` enums format combinations as the CLR does ("Bold, Italic", zero name, numeric fallback). Stage 217's RejectFlags now matches the CLR. |
| eebb85ce | compiler-structure (Claude) | Compiler crash (IndexOutOfRange) in Stage 654's `ExceptionTypeNames.Named` when a class layout has no assembly image (a runtime type descriptor widened to Object): such layouts are skipped. Found by Stage 687's DescriptorReceiver on this branch. |
| 9b602aa1 | A | SystemEvents' window thread: EnsureSystemEvents replaced by hash-guarded body substitution, window on the UI thread (decision 0219, Stage 757). Edge then stops at the located Dictionary.TryGetValue trap (lane G) |
| 95e43473 | C2 (Claude) | Decision 0221 (Stage 762): instruction traps. A located -2 traps only its instruction, so methods with one rare unsupported branch run their normal paths. In trapping builds a -1 or -6 becomes a method trap (kinds "compiler -1" / "unresolved -6") |
| c1c17f42 | G1 | Stage 659: Span<T>.ToArray() for char/byte/int spans (native or managed owner), clearing UTF8EncodingSealed.GetBytesForSmallInput [CoreLib 19464 @0x3a] (Encoding.UTF8.GetBytes) |
| f5f1eea9 | G1b | Stage 678: `UTF8Encoding.GetByteCount(string)` runs in Edge (startup #415): string pins pass to CoreLib transcoder inputs, `Unsafe.ReadUnaligned/WriteUnaligned<T>(void*)` are ldind/stind. GetBytes (Span<byte>(void*,int).ToArray, G1) and GetString (byte[] pin proof) remain. |
| 08471092 | G1b | Stage 676: bool/byte parameter addresses are a byte cell (BooleanLocation/WritableByteLocation), clearing the Edge run's first trap `System.Value::Create` [Windows.Core 0x06000984 @0x1B]. |
| df1a3eaa | compiler-structure (Claude) | Stage 685: `castclass`/`isinst EventArgs` (decision 0217 follow-up) clears `Control::InvokeMarshaledCallbackDo` @104 (#232 startup row 2968). Exact test over the compiler-owned EventArgs struct and the EventArgs class layout's heap. |
| 3e9328d0 | C3b | `LayoutUtils.Stretch` @48 (Size ctor) and `TableLayoutPanel.OnPaintBackground` @213 (Rectangle ctor), Stage 696: in-place constructor arguments with compare-branch conditionals and struct element getters. |
| 8eb85098 | G1 | Stage 659: Buffer.Memmove<char> outside fresh strings lowered (CharacterMove), clearing SpanHelpers.Memmove [CoreLib 7869 @59] for char copies (first JIT 55) |
| 4fbfccc6 | C3b | Build time: the plain WinForms trapping build took 30+ min, all in decision 0188's relation table (negative interface proof per pair). Cached per source, it now takes 511 s. |
| 1f65a01b | G4 (Claude) | Startup row `Label.GetPreferredSizeCore` (SWF 8348, method-level): a ref struct field of a ref struct (`GdiCache.ScreenGraphicsScope` holding `ScreenDcCache.ScreenDcScope`) is now allowed when the nested type holds no spans (Stage 781). |
| 295d3f54 | C3b | Build time: interfaces each relation-table source implements are collected once, and interface-map checks are cached. The plain WinForms trapping build is 237 s with a byte-identical module. |
| dafa0605 | C2 (Claude) | Stage 662: `ComponentManager.FPushMessageLoop` @0x100 (native-forwarder borrow of `in msg`) and `ComponentThreadContext.GetMessageLoopInternal` @0x43 (ComScope `T**` out-parameter), decision 0215 amendment |
| 831b0e8a | G1b | Decision 0225 / Stage 676: single-scalar struct members of explicit layouts (System.Value's PackedColor) are that scalar at their offset; clears `Value(Color)` (startup #1331 .ctor). TryGetValue's `ldflda Union::PackedColor; call Extract` receiver remains. |
| c8dcf980 | G1 | Stage 652: MemoryExtensions.IndexOfAny<char> with three needles [CoreLib 6602 @73] and with a span of needles [6604 @269], lowered at the call site |
| f5144708 | Claude (lane A) | Stage 759: LibraryImport stubs of hosted Win32 functions bind whatever the DLL name's case (`NativeImports.Find` compares `.dll` names as Windows does). SystemEvents' `GetModuleHandleW` (the `SystemEvents.Initialize` EntryPointNotFound, Stage 757's stop), `GetProcAddress`, `GetCurrentThreadId`, `CreateWindowExW`, `RegisterClassW`, `GetClassInfoW`, `RegisterWindowMessageW` and `GetWindowThreadProcessId` (signed DWORD gate) now reach the win32 host. |
| f4899179 | compiler-structure (Claude) | Startup `ArgumentNullException` (EnableVisualStyles → GetTempPath → `NativeLibrary.TryGetExport(0, ...)`): desktop launches register kernel32 `GetTempPath2W`/`GetTempPathW` (`desktop-kernel32.mjs`, the one place for desktop kernel32 exports) over a writable `C:\StandardWasm\Temp` in the mount, now rooted at `C:\StandardWasm`. Stages 363, 394, 165, 74 pass; Edge confirmation deferred. |
| d2b4f31d | G1 | Stage 652: RuntimeHelpers.IsBitwiseEquatable<T> folded (its IL body throws InvalidOperationException), which silently killed MemoryExtensions searches over non-char T such as SearchValues.Create's Contains<bool>; ToString-form Unsafe placeholders are now located traps |
| afc016f2 | compiler-structure (Claude) | Stage 701: a struct constructor chained on its own receiver through an `x ?? throw` guard binds (`ValueOperands.NullGuard`), clearing `Guid::.ctor(byte[])` @22 (#232 startup row 79). `Guid(string)` @0x29 (`this = …`, #271) and Guid's Unsafe/Vector128 paths remain. |
| c72f71cd | Claude (lane A) | Stage 790: `Application.GetSystemColorModeInternal` @0x20 (`Registry.GetValue(...) as int?`): `isinst Nullable<T>` tests as `isinst T`, and `unbox.any Nullable<T>` gives no value for null and T's value for a boxed T (`NullableBoxing`, primitive and enum T; struct T stays -2). |
| de192cc3 | compiler-structure (Claude) | Stage 702: `PropertyStore.TryGetValue` @73 (`box !!0` of `Color?`/`FormCornerPreference?` in `return value is not null`): a `Nullable<T>` box that only meets a null test (cgt.un, ceq, brtrue/brfalse) reads `hasValue` (`BoxNullTests`). Other `Nullable<T>` boxes stay -2. Also removed conflict markers and stale duplicate rows (744248ce as 668, 46606c61 as 689, a repeated 37602bcf) left by earlier merges in this table. |
| 8da8f025 | G4 (Claude) | Startup rows `RefCountedCache` Find @38 / Add @47: overrides spelling `Base<..., ValueTuple<...>>.CacheEntry` where the slot says `CacheEntry<!0,!1,!2>` now match (the signature walk skips a generic parameter's whole subtree), Stage 782. `WeakReference<T>.TryGetTarget` (CoreLib 881 `ComAwareWeakReference`) is a separate stop. |
| a36e469c | compiler-structure (Claude) | Stage 703: `UnmanagedMemoryStream.ReadCore` @20 (`ldflda _length` for `Volatile.Read(ref _length)`, a `nuint` field): nint and nuint class fields share the `NativeIntLocation` (`ValueFieldProjections`). `Interlocked.Exchange(ref nuint)` still stops inside CoreLib (not on the startup path). |
| 4ca84c9d | C2 (Claude) | Stage 763: PInvokeCore.GetWindowText @0x59 (BufferScope<char> pin): a native view pins at its address, a managed view traps |
