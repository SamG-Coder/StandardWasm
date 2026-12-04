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
| 37602bcf | G4 (Claude) | Three -1 build stops became located -2s (Stage 684). TypeConverter 1147 IL 0x32 is a Type-class argument to a descriptor-bound dispatcher (the converse of DescriptorAsClass). SWF 18401 IL 0x12 is a descriptor/class Type store. System.Collections 495 IL 0x0C is `SortedList.GetEnumerator` returning a boxed struct as an interface. The native trapping build then ends at -2 [module] after 553 traps; that stop is not from these checks. |
| 744248ce | C2 (Claude) | Stage 760 (renumbered from a duplicate 668): `BufferedGraphicsContext.CreateCompatibleDIB` @26 (`sizeof BITMAPINFO`). Native layouts now measure generic value fields (`VariableLengthInlineArray<RGBQUAD>`) |
| aa73bccc | C2 (Claude) | Stage 674: `PInvoke.DrawTextEx` @0x0D (Primitives row 22). A `ReadOnlySpan<char>` pin passes through `PWSTR` to `DrawTextExW` as a read-only input guarded by DT_MODIFYSTRING (decision 0112 amendment). Startup census: 256 → 254 traps |
| 364861bf | C3b | Invalid module at `RegionScope::.ctor` (`struct.new` needs 2 args, got 1): lent constructor and native-frame cells now use the module's cell layout (decision 0106) rather than the frame's root tracking. |
| 0437767e | C2 (Claude) | Stage 761: `Icon.Initialize` (Drawing.Common row 883) at pc -1, its `ICONDIR` local (Pack = 2). Pack = n is accepted when every field is a primitive no wider than n (decision 0219). The method now stops at IL 0xF6 |
