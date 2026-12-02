# Stage 493 · Thread runtime calls on one thread

Run `npm run demo -- stage-493-thread-runtime --no-rebuild` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge,
after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a specific compiler.

Lane E of #329 (decision 0172). These are the next census-ranked runtime QCalls that a host can answer for a launch's single
managed thread. `kernel32-host.mjs` answers them, and the cases reach them through their CoreLib callers:
- `ThreadNative_SpinWait`, through `Thread.SpinWait`;
- `ThreadNative_YieldThread`, through `Thread.Yield`;
- `ThreadNative_InformThreadNameChange`, through `Thread.Name`;
- `DebugDebugger_Log`, through `Debugger.Log`.

`ThreadNative_Start` (`Thread.Start`) is a located error, because a launch runs one thread.

One `Cases.cs` runs on the Windows x86 CLR main thread and in Edge, through the launch host.

| Case | Windows x86 result |
| --- | --- |
| `SpinAndYield` | `SpinWait` with 0, 1 and 1000 iterations and `Yield` return (Yield's result depends on which other threads are ready, so only completion is compared) |
| `ThreadName` | the main thread starts unnamed, takes a name, and can be renamed |
| `DebuggerLog` | `Debugger.Log` with and without a category and message returns; `Debugger.IsAttached` is false |

Without compiling, the runner also checks that `Thread.Start` and a foreign thread handle are located errors, and that
`YieldThread` reports that no other thread ran.
