# Stage 401 · WinForms startup imports

Stage 401 records which native entries the unchanged [Stage 72](../stage-72-winforms-windows-reference/README.md)
reference app binds on Windows, in first-use order, from just before `Main` to WinForms' first
`Application.Idle`. It then reports which of them no browser host answers yet, before the compiler
reaches them (#329).

```
node demos/stage-401-winforms-startup-imports/run.mjs
```

The default run needs only Node. It reads the recordings in [recorded/](recorded/), builds the set
of entries the browser launch answers ([registry-keys.mjs](registry-keys.mjs)), and writes
[results.md](results.md). It starts no app, window, browser or desktop.

## How the recordings were made

`--capture-windows` re-records them, on Windows only, and is the only path that runs the real app.
Following the owner's direction and the coordinator's conditions on #329:

- **[StartupHook](StartupHook/StartupHook.cs)** is a `DOTNET_STARTUP_HOOKS` assembly, so the app's files stay as published.
  - It redirects coreclr.dll's import slot for `GetProcAddress` to a logger. That logger forwards to the real function and appends one record to a preallocated native buffer, without allocating, locking or calling a P/Invoke.
  - CoreCLR binds every P/Invoke stub (`DllImport`, `LibraryImport` and CsWin32 alike) and every `NativeLibrary.GetExport` through `GetProcAddress`, so the log is the first-use order of each stub's entry.
  - At the first `Application.Idle` the hook restores the slot, writes JSON and exits.
- **[Capture](Capture/Program.cs)** runs one apphost on a private `CreateDesktop` desktop in the current window station.
  - It never calls `SwitchDesktop` and never starts anything on the input desktop, so the app's windows never appear on screen, in the taskbar or in Alt+Tab.
  - The app starts suspended inside a job object with `KILL_ON_JOB_CLOSE`, under a hard timeout (60 s).
  - The desktop is closed in `finally`, after the process tree has exited.
- **[run.mjs](run.mjs)** publishes the app for x64 and win-x86, where win-x86 has wasm32's pointer width. It captures each three times and requires identical event lists before writing `recorded/startup-imports.<arch>.json`.

The first recording, on 2026-12-03, took six runs: three per architecture, 356–805 ms each. A
watcher on the input desktop saw no visible window.

## Reading the results

Each table row is one binding, with the last assembly that loaded before it. The browser host column says which host answers the entry:
- `registry`: typed native imports, decision 0083;
- `win32`: the compiler's named `standardwasm:win32` imports;
- `windows-version`: the CoreLib version leaf;
- `compiler`: an allocator the compiler lowers onto the module's native heap (decision 0138), such as `_aligned_malloc`. Its bad-alignment trap matches ucrt's fast-fail on Windows x86 (`0xC0000409`);
- **missing**: no host answers it yet.

## Limitations

- **First binding only.** There are no call counts or arguments. An entry repeats when several stubs bind it.
- **`GetProcAddress` only.** Native-to-native calls and the runtime's own static imports are out of scope.
- **Earlier ThreadContext.** Subscribing to `Application.Idle` when System.Windows.Forms loads creates the UI thread's WinForms ThreadContext a little earlier than the app would. The recordings mark the point with `idle-subscribed`.
- **Hand-maintained key set.** [registry-keys.mjs](registry-keys.mjs) mirrors the `wantsNative` branch of `stage-74-executable-entry/resource-host.mjs` and must be kept in step when hosts are added there.
