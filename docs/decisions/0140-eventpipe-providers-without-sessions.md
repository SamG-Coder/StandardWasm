# 0140 · EventPipe providers without sessions

Status: proposed by lane E of #329, Stage 481. It extends decision 0118 (ETW without sessions) and uses
decision 0083's typed native imports.

## Problem

Every CoreCLR `EventSource` registers its provider twice: with ETW through `advapi32` (decision 0118)
and with EventPipe through the `EventPipeInternal_*` QCalls. The WinForms census reaches five of them
behind `NativeRuntimeEventSource`, the provider `System.Threading.Lock` uses for contention events:
`CreateProvider`, `DefineEvent`, `DeleteProvider`, `EventActivityIdControl` and `WriteEventData`. No
registry implemented them, so once the compiler lowers `NativeRuntimeEventSource`'s type initializer
(lane A), its constructor would raise `EntryPointNotFoundException`.

## Decision

`eventpipe-host.mjs` keeps EventPipe's provider and activity-ID state for a launch. A launch has no trace
session, so no provider is ever enabled: the CLR never invokes a provider callback, and every write is
dropped. Stage 481 compares these rules with the CLR's own EventPipe on Windows x86 with no session
attached:
- **Providers:** each `CreateProvider` returns a new provider, even for a name already in use.
  `GetProvider` matches names case-sensitively and returns the earliest live provider of that name, or 0.
  `DeleteProvider` removes the provider and its events.
- **Events:** each `DefineEvent` returns a new handle, even for an identical definition. Metadata is
  bounds-checked and not interpreted.
- **Writes:** `WriteEventData` to a live event is dropped after its descriptors and GUID pointers are
  bounds-checked.
- **Activity IDs:** the EventPipe activity ID is its own per-thread value, separate from ETW's. Control
  codes are Windows': 1 Get, 2 Set, 3 Create, 4 GetSet, 5 CreateSet. Others return 1 and leave the ID.
  Create makes a random version 4 GUID with the RFC 4122 variant, as the CLR's `minipal_guid_v4_create`
  does.
- **Handles** are opaque nonzero words shared by providers and events, so the two never coincide.

## Semantic differences

- The CLR dereferences provider and event handles as native pointers. A deleted or unknown handle given to
  `DefineEvent`, `DeleteProvider` or `WriteEventData` is a located error here, where the CLR's behaviour
  is undefined.
- A Windows process may already hold runtime providers, such as `Microsoft-Windows-DotNETRuntime`, before
  managed code runs. A launch holds only the providers its code creates. Stage 481 uses its own provider
  names, so it doesn't depend on either history.

## Limitations

- Session entries (`Enable`, `Disable`, `GetSessionInfo`, `GetNextEvent`, `SignalSession`,
  `WaitForSessionSignal`) are not registered. A launch can't be traced, so a reached call raises
  `EntryPointNotFoundException`. A future browser trace session needs its own decision, as 0118 notes for
  ETW.
- The `NativeRuntimeEventSource_Log*` QCalls are reached only when a session enables the runtime provider.
  They stay unregistered.
