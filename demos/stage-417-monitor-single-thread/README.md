# Stage 417 · Monitor on one thread

Run `npm run demo -- stage-417-monitor-single-thread --no-rebuild` on Windows with the .NET 10 SDK, the
x86 runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a
specific compiler.

Lane E of #329 (decision 0144). The compiler lowers `System.Threading.Monitor` members onto the
`standardwasm:threading` `changeMonitorDepth` import:
- `Enter` and `Exit`, as before;
- every `TryEnter` overload with an `int` timeout or a `ref bool` flag;
- `Pulse`, `PulseAll`, and `Wait` with a zero timeout.

A launch runs managed code on one thread, so entry always succeeds and nests. A wait that only another
thread's `Pulse` could end is a located error from the host.

One `Cases.cs` runs on the Windows x86 CLR's main thread and in Edge through the Stage 74 launch host.
Every case must match, and no case may import a native entry.

| Case | Windows x86 result |
| --- | --- |
| `NestedLocks` | nested `lock` statements on one and two objects run all 4 bodies |
| `EnterTakenAndExit` | the flag is set; an extra `Exit` throws `SynchronizationLockException` |
| `TryEnterOverloads` | `TryEnter(o)`, `(o, 0)`, `(o, 25)`, `(o, ref t)` and `(o, 0, ref t)` succeed and nest; 5 exits balance them, and a sixth throws |
| `TryEnterArguments` | null → `ArgumentNullException`; timeout -2 → `ArgumentOutOfRangeException`; a flag already true → `ArgumentException` |
| `Pulses` | `Pulse`/`PulseAll` while owning do nothing; without ownership they throw `SynchronizationLockException` |
| `WaitZero` | `Wait(o, 0)` while owning returns false and keeps the lock; without ownership it throws |

The runner also checks the host contract directly: delta 0 reports ownership, and delta 2 (an unbounded
or timed wait) is a located error.
