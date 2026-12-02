# 0172 · Thread runtime calls on one thread

Status: proposed by lane E of #329, Stage 493. It extends decision 0142, which covers the launch thread's `IsBackground`.
The entries are the next census-ranked runtime QCalls whose arguments a host can read: `ThreadNative_SpinWait` (3,446 reverse
dependents), `ThreadNative_YieldThread` (3,139), `DebugDebugger_Log` (2,414), `ThreadNative_InformThreadNameChange` (1,983)
and `ThreadNative_Start` (1,977).

## Decision

A launch runs managed code on one thread:
- **`SpinWait(iterations)`** returns at once. On Windows it only burns processor time.
- **`YieldThread()`** is `SwitchToThread`, which reports whether another thread was ready to run. A launch has none, so it
  is FALSE.
- **`InformThreadNameChange(ThreadHandle, name, length)`** tells the runtime and a debugger the new name. CoreLib keeps the
  name itself, so the launch checks that the handle is its thread (decision 0142's backing word) and that the characters
  are readable.
- **`DebugDebugger_Log(level, category, message)`:** no debugger is attached to a launch, so the message is dropped, as on
  Windows without one.
- **`ThreadNative_Start`** (`Thread.Start`) would create a second managed thread. It is a located error.

## Not covered

`ThreadNative_SetPriority`, `ThreadNative_Initialize` and `ThreadNative_GetCurrentThread` take an `ObjectHandleOnStack` (a
managed-reference address), which decision 0107 keeps out of host imports. They are compiler work, as are the `GCHandle` and
type-system QCalls.

## Verification

Stage 493's three cases match the x86 CLR main thread in Edge, through the launch host. Stages 416 and 390 still pass.
