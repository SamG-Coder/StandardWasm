# Stage 419 · Process environment, system directory and FreeLibrary

Run `npm run demo -- stage-419-process-environment --no-rebuild` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a specific
compiler. The Windows oracle is recorded in `oracle.json`. Re-record it on Windows x86 with
`STANDARDWASM_RECORD_ORACLE=1` after changing the fixture or the script.

Lane E of #329 (decision 0152). These are the top-ranked native entries beyond the WinForms first idle that no
lane owned:
- `kernel32!GetEnvironmentVariableW` and `ExpandEnvironmentStringsW`, answered by `kernel32-host.mjs` from the launch environment.
- `kernel32!GetSystemDirectoryW`, also in `kernel32-host.mjs`.
- `kernel32!FreeLibrary`, registered by `resource-host.mjs` on the launch's dynamic-library host.

The oracle runs the 20-operation script in a child process created with exactly the launch's environment block:
`SystemDrive=C:`, `SystemRoot=C:\Windows` and `windir=C:\Windows`. It uses a zeroed `STARTUPINFOW` and no
window. Edge compiles the same fixture and replays the script through the launch host. Text compares through a
case-folded hash, so the Windows install's `C:\WINDOWS` spelling matches the launch's `C:\Windows`.

| Operation | Windows x86 result |
| --- | --- |
| `GetEnvironmentVariableW` `SystemRoot`, `SYSTEMROOT`, `windir`, `SystemDrive` | the value's length; names match case-insensitively |
| a missing variable | 0, `ERROR_ENVVAR_NOT_FOUND` (203) |
| too small a buffer, or none | the size needed, terminator included |
| `ExpandEnvironmentStringsW` | the length with its terminator. A defined `%NAME%` is replaced; an unknown one and a lone or doubled `%` are kept. |
| `ExpandEnvironmentStringsW` with too small a buffer | the size needed |
| `GetSystemDirectoryW` | 19 (`C:\Windows\system32`); with too small a buffer, 20 |
| `FreeLibrary(0)`, `FreeLibrary` of an unknown handle | FALSE, `ERROR_MOD_NOT_FOUND` (126) |
