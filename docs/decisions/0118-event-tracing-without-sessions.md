# 0118 · Event tracing without sessions

Status: proposed by lane E of #329 (issue #274), Stage 392. It builds on decisions 0083 and 0107
(typed native imports, one-word values) and 0113 (platform services per launch).

## Problem

On Windows, CoreLib's `EventSource` is an ETW provider. Constructing one calls ADVAPI32
`EventRegister`, sets provider traits with `EventSetInformation`, may write with
`EventWriteTransfer`, keeps a per-thread activity ID with `EventActivityIdControl`, and finally
calls `EventUnregister`. These entries rank high among the WinForms startup's reached P/Invokes
(about 2,300 reached methods depend on `EventActivityIdControl`). Decision 0107 makes their
CoreLib declarations lowerable, so the host must answer them. A browser has no ETW.

## Decision

`advapi-host.mjs` answers them as a Windows machine on which **no trace session enables the
launch's providers**. That is an ordinary Windows state, not an approximation:

- `EventRegister` validates its pointers (a null GUID or output is `ERROR_INVALID_PARAMETER`) and
  returns a fresh nonzero 64-bit `REGHANDLE`. The enable callback is a decision 0107 function
  pointer slot. It is never called, because no session exists to enable the provider.
- `EventWriteTransfer` to a live registration returns `ERROR_SUCCESS`, and nothing is kept, which
  is what happens when nobody listens. An unknown or unregistered handle is
  `ERROR_INVALID_HANDLE`, as are `EventUnregister` and `EventSetInformation` on one.
- `EventSetInformation` accepts `EventProviderSetTraits`. A class beyond `MaxEventInfo` is
  `ERROR_NOT_SUPPORTED`. The other defined classes are not modelled and throw a host error that
  names the class.
- `EventActivityIdControl` keeps the launch thread's activity ID, starting at zero, with Windows'
  `GET_ID`, `SET_ID`, `CREATE_ID`, `GET_SET_ID` and `CREATE_SET_ID` semantics. Created IDs are
  random version 4 GUIDs: Windows documents only that they are locally unique, and Stage 392
  checks only that. Other control codes are `ERROR_INVALID_PARAMETER`.

Stage 392 records every rule above against the real advapi32.

## Limitations

- A launch cannot be traced: a future browser trace session (for example the developer tools)
  would need its own decision to enable providers and receive events.
- The EventPipe QCalls (`EventPipeInternal_*`) behind the same `EventSource` are runtime entries
  with no Windows DLL to compare against. They are not registered, so a reached call raises
  `EntryPointNotFoundException` (decision 0083) until a CoreLib-level fixture covers them.
