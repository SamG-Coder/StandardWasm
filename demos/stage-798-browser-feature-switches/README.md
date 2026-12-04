# Stage 798 · Browser feature switches: EventSource off

Run `npm run demo -- stage-798-browser-feature-switches` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge.

Decision 0226: .NET's browser-wasm target defaults `EventSourceSupport` to false
(`System.Diagnostics.Tracing.EventSource.IsSupported`). The compiler folds that switch's `FeatureSwitchDefinition`
getter to `false`, as ILLink does for a browser publish. `EventSource`'s constructor then returns before
`Initialize`. WinForms reaches that constructor through `ArrayPool<char>.Shared` (`ArrayPoolEventSource`), and
`Initialize` was a method trap.

[Fixture](Fixture/Kernels.cs) has a user `EventSource` subclass. The [oracle](Oracle/Oracle.csproj) runs it on the
x86 CLR with `<EventSourceSupport>false</EventSourceSupport>`, the same switch, so the expected values are .NET's
browser behaviour:
- the source is not enabled;
- its `Name` is null;
- writing an event does nothing.

Node and Edge must match, as a trapping build that fires no trap. EventSource's write paths stay compiled but never
run; the runner gives their host imports stubs that fail the stage if called.
