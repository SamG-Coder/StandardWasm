# Stage 481 · EventPipe providers without a session

Run `npm run demo -- stage-481-eventpipe-providers --no-rebuild` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a
specific compiler.

Lane E of #329 (decision 0140). Every `EventSource`, `NativeRuntimeEventSource` included, registers its
provider with EventPipe through CoreCLR's `EventPipeInternal` QCalls as well as with ETW (decision 0118).
WinForms reaches these entries behind `System.Threading.Lock`'s contention events.
`demos/stage-74-executable-entry/eventpipe-host.mjs` answers them for a launch, which has no trace session.

One `Cases.cs` runs in two places:
- **Edge:** through raw `DllImport("QCall")` declarations (`Fixture/PipeImports.cs`), compiled by the
  self-hosted compiler and answered by the launch registries.
- **Windows (x86 CLR):** through reflection onto CoreLib's internal `EventPipeInternal` methods
  (`Oracle/PipeWindows.cs`), the CLR's own EventPipe with no session attached. An ordinary assembly can't
  bind QCalls.

ETW's `EventActivityIdControl` is the real `advapi32` import on both sides.

| Case | Windows x86 result |
| --- | --- |
| `ProviderLifecycle` | A second provider with the same name is new and distinct. `GetProvider` finds the first, then the second after the first is deleted, then none. |
| `ProviderNames` | An unknown name gives 0. Lookup is case-sensitive, and a deleted name gives 0. |
| `Events` | Every `DefineEvent` returns a new handle, even for an identical definition. Writes with no session are dropped. |
| `ActivityBasics` | Get, Set and GetSet return 0. The ID starts zero, and GetSet returns the old ID. |
| `ActivityCreate` | Create returns a version 4 GUID with variant `10` and leaves the current ID. CreateSet returns the old ID and sets a fresh one. |
| `ActivityInvalid` | Control codes 0, 6 and 99 return 1 and leave the ID. |
| `ActivityIsolation` | The EventPipe activity ID and ETW's are separate values. |

Handles are compared only by identity and zero-ness. Session entries (`Enable`, `GetNextEvent` and the
rest) are not registered, because a launch can't start a session.
