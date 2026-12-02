# 0144 · Monitor on one thread

Status: proposed by lane E of #329, Stage 417. It extends the compiler's existing `Monitor.Enter`/`Exit`
lowering onto the `standardwasm:threading` `changeMonitorDepth` import.

## Problem

The WinForms census lists `qcall!Monitor_Enter_Slowpath` and `Monitor_Exit_Slowpath` as unimplemented
native entries. They are reached only from CoreLib's own `Monitor.Enter`/`Exit` bodies, and those bodies
never run in a compiled program: the compiler replaces every `Monitor.Enter(object)`,
`Enter(object, ref bool)` and `Exit(object)` call site with `changeMonitorDepth`. The census lists them
because its reach analysis doesn't model that replacement. Their argument, `ObjectHandleOnStack`, is a
managed-reference address that decision 0107 keeps out of host imports, so they could not be registry
entries anyway.

The Monitor members that were *not* replaced fell into CoreLib bodies that don't compile:
`Wait` (from `ManualResetEventSlim.Wait`), `Pulse` (`SemaphoreSlim.Release`), `PulseAll`
(`ManualResetEventSlim.Set`) and every `TryEnter`.

## Decision

`MonitorMetadata` recognises these further members by name and exact signature, in CoreLib MethodDefs and
in MemberRefs to the threading assemblies. The compiler lowers them as `BranchIl.Monitor` records whose
extra field is `MonitorWasm.FirstMember` plus the member. A managed program runs on one thread, so the
only possible owner of a lock is the current thread:
- **`TryEnter(object)`, `TryEnter(object, int)`:** always succeed and nest, like `Enter`. The result is
  true. A null object is `ArgumentNullException`, and a timeout below -1 is
  `ArgumentOutOfRangeException`.
- **`TryEnter(object, ref bool)`, `TryEnter(object, int, ref bool)`:** fold their `ldloca` like
  `Enter(object, ref bool)` and behave the same way. A flag that is already true is `ArgumentException`.
  The timeout is validated.
- **`Pulse`, `PulseAll`:** `SynchronizationLockException` unless this thread holds the lock. Otherwise
  they do nothing, since no other thread can be waiting.
- **`Wait(object, 0)`:** needs ownership, and returns false at once, still owning the lock.
  `Wait(object)`, `Wait(object, -1)` and positive timeouts could end only by another thread's `Pulse`
  (or, for a positive timeout, by the clock while no thread could pulse). The host raises a located
  error rather than returning early. A positive timeout would need the launch clock to advance, and
  returning early would make timed loops spin.

The host's `changeMonitorDepth(object, delta)` gains two deltas: 0 reports whether this thread holds the
lock, and 2 is the diagnosed wait. Delta 1 (enter) and -1 (exit, 0 for an unmatched exit) are unchanged.

## Compiler touch points

- `src/AssemblyReader/MonitorMetadata.cs`, `src/PortableCompiler/MonitorWasm.cs`: the members, emission
  and stack shape.
- `StackDepths.cs`: the `kind == Monitor` transition, which now has 1 or 2 operands and an optional bool.
- `BranchWasm.cs`: one dispatch branch before the existing Monitor branch.
- `MethodCompiler.cs`: the `EnterTaken` fold accepts the two `TryEnter` flag forms, the Monitor dispatch
  accepts the lowered members, and the capacity pass adds `ArgumentOutOfRangeException`.

## Verification

Stage 417 runs one `Cases.cs` on the Windows x86 CLR's main thread and in Edge:
- nested locks;
- `Enter(ref taken)` and an extra Exit;
- every `TryEnter` overload, nested, with the exits balancing them;
- `TryEnter` argument errors;
- `Pulse`/`PulseAll` with and without ownership;
- `Wait(object, 0)` with and without ownership.

All 6 cases match, and the compiled cases import no native entry. The runner also checks the host's
ownership query and the wait diagnostic. A Wasm-hosted self-compile of the bootstrap compiler matches its
CLR-compiled bytes.

## Limitations

- `TryEnter` and `Wait` overloads taking `TimeSpan`, and `Wait(object, int, bool)`, aren't recognised and
  keep their CoreLib bodies.
- `Monitor.IsEntered` and `LockContentionCount` aren't lowered.
