# 0113 · Single-thread platform services for the WinForms launch

Status: proposed by lane E of #329 (issue #274), Stage 390. It builds on decision 0083 (typed
native imports and the host registry) and decision 0024 (only the Windows platform layer is
replaced).

## Problem

The unchanged WinForms startup reaches 773 distinct DLL entry points. A signature scan of the
installed x86 packs shows that 75 of the 108 reached KERNEL32 entries, 16 of 21 ADVAPI32 entries,
8 of 14 OLE32 entries and 58 of 164 QCalls already have blittable scalar or pointer signatures,
which the decision 0083 thunk lowers today. They only lacked a host registry. The launch
registered just `windowsScalars` and `windowsClock`, two of the reached entries.

Many of these entries are about threads: critical sections, condition variables, events and
waits. A launch has one guest thread, and nothing else runs while managed code is inside an
import.

## Decision

- **Registries per area.** `demos/stage-74-executable-entry/kernel32-host.mjs`
  (`createKernel32Registry`) and `ole-host.mjs` (`createOleRegistry`) build decision 0083
  registries for one launch. `platform-services.mjs` (`createPlatformServices`) combines them with
  `windowsPointers`, and `resource-host.mjs` spreads the result into the launch registry with one
  line. Later lane E areas (ADVAPI32 registry reads, globalization) add their registries to
  `createPlatformServices`.
- **One process, one thread.** Process and thread IDs come from the launch's window state
  (`window-state.mjs`, `getCurrentProcessId`/`getCurrentThreadId`), so KERNEL32 and USER32 agree.
  `resource-host.mjs` creates that state once (`windows ??= createWindowState()`) and gives it to
  both hosts.
- **One handle table.** `thread-handle-host.mjs` exports `kernelHandleTable(memory)`, a
  launch-scoped table keyed by the memory 0 the launch lends. The named DuplicateHandle,
  CloseHandle and GetExitCodeThread bindings and the registry's events and CoreLib CloseHandle
  share it, as one Win32 process shares its handles. The pseudo handles -1 and -2 name
  themselves.
- **Waits under one thread.** The guest thread is the only one that could signal an object:
  - A satisfiable wait succeeds at once, with Windows' auto-reset and WaitAll rules.
  - A finite unsatisfiable wait lets its time pass and times out (`WAIT_TIMEOUT`, or `FALSE` with
    `ERROR_TIMEOUT` for `SleepConditionVariableCS`). Imports are synchronous, so the host busy-waits
    on its monotonic clock, and the guest thread is blocked, as it would be on Windows.
  - An INFINITE unsatisfiable wait, `Sleep(INFINITE)`, or an INFINITE condition-variable sleep is a
    deadlock on Windows too. The host throws an Error naming the entry ("would wait forever")
    instead of hanging the page.
- **Undefined use is diagnosed.** Entering a critical section that was never initialized, leaving
  or sleeping on one the thread does not own, and an `OleUninitialize` without a matching
  `OleInitialize` throw. Named events and `SECURITY_ATTRIBUTES` need a kernel object namespace and
  inheritance that one launch does not have, so they throw too. Pointers go through
  `nativeBytes`, so null and out-of-range addresses are the decision 0083 access violation. The
  `CRITICAL_SECTION` bytes stay opaque: the host keeps the recursion count by address.
- **Apartment.** The CLR initializes COM for the main thread before Main runs. The launch takes
  that apartment from `platform.apartment`: "sta" for an `[STAThread]` Main (WinForms), which is
  the default, or "mta". Windows (Stage 390) then answers `OleInitialize` with `S_OK` for the first
  OLE initialization in the STA, even though COM is already initialized, `S_FALSE` when nested,
  `E_INVALIDARG` for a reserved pointer, and `RPC_E_CHANGED_MODE` in an MTA.
- **Runtime identity.** The launch thread is the CLR main thread: the InternalCall
  `Environment.get_CurrentManagedThreadId` is 2, which .NET 10 gives the main thread on x86 and x64,
  and `GC.GetMaxGeneration` is 2 (workstation GC).
- **Clocks.** The host clock's origin is the launch's boot. `GetTickCount64` is whole
  milliseconds and `QueryUnbiasedInterruptTime` 100 ns units, both monotonic. `GetSystemTime` is
  the UTC wall clock with its weekday.

## Measurement

The Stage 117 census registry coverage (`demos/stage-117-winforms-census/run.mjs`) now counts every
registry a launch registers. With this step it moves from 2 to 31 of the 773 reached DLL entry
points (lane A's census on main `fa4ef5ca`), and to 34 with the decision 0114 registry reads, and to 39 with the decision 0118 event tracing entries.

## Limitations and next steps

- Wrapper-typed declarations (CsWin32 `HANDLE GetCurrentProcess()`, `BOOL CloseHandle(HANDLE)`,
  `HRESULT OleInitialize(void*)`) reach the same registry entries through decision 0107 (Stage 390,
  WrapperDeclarations). Declarations that a dedicated `Win32ModuleBinding` matches keep their
  `standardwasm:win32` import, and they share the launch handle table.
- Thread pool, I/O completion ports, file I/O and process memory queries are not registered. A
  reached call raises the CLR's `EntryPointNotFoundException`, as decision 0083 specifies.
- `LocalAlloc`, `CoTaskMemAlloc` and `ucrtbase!malloc` need the module's own NativeMemory heap
  (decision 0104), which the host cannot reach. They need a thunk that calls the in-module heap
  and are a separate step.
- ADVAPI32 registry reads against a documented browser registry snapshot, `FormatMessageW`, and
  globalization (NLS entries and System.Globalization.Native, coordinated with #206) follow as
  their own stages.
