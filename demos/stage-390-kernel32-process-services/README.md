# Stage 390 · KERNEL32 process services

Run `npm run demo -- stage-390-kernel32-process-services` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test` has built the self-hosted compiler. Use
`STANDARDWASM_COMPILER_PATH` to test a specific compiler. The runner records the compiler's SHA-256
in `artifacts/kernel32-process-services/run-*/results.json`.

Lane E of #329 (issue #274, decision 0113). The fixture is an ordinary .NET Standard 2.0 library
whose `[DllImport]`s have blittable scalar and pointer signatures, so the decision 0083 thunk lowers
them with no compiler change. On the x86 CLR they call the real `kernel32` and `ole32`, and the
results are the oracle. In Edge the same DLL runs against
`demos/stage-74-executable-entry/kernel32-host.mjs` and `ole-host.mjs`, which the Stage 74 launch
registers through `platform-services.mjs`. Each case returns properties that hold on both systems,
never a raw ID or clock value. They are packed into one `long`: up to six fields of -100..899, three
decimal digits each, with booleans as bit masks. General string and `Int32` formatting isn't
lowered yet, so the cases don't build strings.

| Case | What it checks |
| --- | --- |
| PseudoHandles | `GetCurrentProcess` = -1, `GetCurrentThread` = -2 |
| Identities | `GetCurrentProcessId`/`GetCurrentThreadId` nonzero, stable and distinct |
| Clocks | `GetTickCount64` monotonic; a 20 ms `Sleep` advances `QueryUnbiasedInterruptTime` by at least 10 ms |
| SystemTimeFields | `GetSystemTime` fields in range, weekday consistent with the date |
| ThreadErrorMode | initial mode 0, previous mode returned, undefined bit = `ERROR_INVALID_PARAMETER`, null output allowed |
| CriticalSections | recursive enter and leave by the owning thread |
| ConditionVariableTimeout | `CONDITION_VARIABLE_INIT` is null; a 20 ms sleep times out with `ERROR_TIMEOUT` and reacquires the section |
| AutoResetEvent, ManualResetEvent | `CreateEventExW` flags, `SetEvent`/`ResetEvent`, one release per auto-reset signal |
| TimedWait | a 20 ms wait on an unsignaled event lets the time pass and returns `WAIT_TIMEOUT` |
| MultipleObjects | WaitAny index, WaitAll consumption, count 0 = `WAIT_FAILED` with error 87 |
| ClosedHandle | a closed handle fails `CloseHandle`, `SetEvent` and waits with error 6 |
| WrongHandles | `SetEvent` on the process = error 6, a process wait times out, invalid flags = error 87, closing a pseudo handle succeeds |
| OleSingleThreaded | in the runtime's STA: `S_OK`, nested `S_FALSE`, `S_OK` again after balanced uninitialization |
| OleReserved | a reserved pointer = `E_INVALIDARG` |
| OleMultithreaded | in an MTA: `RPC_E_CHANGED_MODE` |
| WrapperDeclarations | the same registry entries behind CsWin32-style `HANDLE GetCurrentProcess()`, `BOOL CloseHandle(HANDLE)` and `HRESULT OleInitialize(void*)` declarations, which decision 0107 lowers |
| RuntimeIdentity | CoreLib InternalCalls on the main thread: `Environment.CurrentManagedThreadId` = 2, `GC.MaxGeneration` = 2 |

The oracle runs every case on a fresh thread in the apartment the browser launch is configured
with (`apartment`, "sta" for an `[STAThread]` Main such as WinForms).

The runner also checks the host contract in Node, without compiling: waits that only another
thread could end (an INFINITE wait on an unsignaled event or on the own thread, `Sleep(INFINITE)`,
an INFINITE condition-variable sleep) throw a "would wait forever" error instead of hanging the
page. Named events, security attributes, entering an uninitialized critical section, leaving or
sleeping on one the thread does not own, a null `SYSTEMTIME*`, and an unmatched `OleUninitialize`
are explicit errors, never stubs.
