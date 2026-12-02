# 0152 · Process environment, system directory and FreeLibrary

Status: proposed by lane E of #329, Stage 419. It builds on decisions 0083 (typed native imports) and 0113
(launch platform services). The entries are the top of the census ranking beyond the WinForms first idle
(posted on #329): `ExpandEnvironmentStringsW` has 4,192 reverse dependents, `GetSystemDirectoryW` and
`FreeLibrary` 3,299 each, and `GetEnvironmentVariableW` 1,780.

## Decision

- **Launch environment.** A launch's process environment holds only the Windows directory variables:
  `SystemDrive=C:`, `SystemRoot=C:\Windows` and `windir=C:\Windows` (`launchEnvironment` in
  `kernel32-host.mjs`).
  - CoreLib's `DOTNET_*` switches are absent, so it takes its defaults, as in a process created with this block.
  - Every other variable is missing (`ERROR_ENVVAR_NOT_FOUND`). A launch has no user profile, path or temporary-directory variables.
  - `GetEnvironmentVariableW` and `ExpandEnvironmentStringsW` follow Windows' buffer contract, case-insensitive names and expansion rules, as Stage 419 records them.
- **System directory.** `GetSystemDirectoryW` is `C:\Windows\system32`, the launch's virtual Windows
  directory. It holds no files the launch can open.
- **`FreeLibrary`** releases a handle from the launch's dynamic-library host (decision 0083's
  `LoadLibraryExW`). An unknown handle, 0 included, is `ERROR_MOD_NOT_FOUND`, as on Windows. The host used to
  report `ERROR_INVALID_HANDLE`. Without a dynamic-library host, a launch holds no module handle, so every
  handle is `ERROR_MOD_NOT_FOUND`.

## Verification

The Windows x86 oracle runs its script in a child process created with exactly the launch environment block,
so the runner's own environment doesn't leak into the recording. Stage 419 replays all 20 operations in Edge,
and all 20 match. The runner checks that the recording's environment is `launchEnvironment`.

## Limitations

- `SetEnvironmentVariableW` and the environment-block entries (`GetEnvironmentStringsW`) aren't registered.
- File queries (`GetFileAttributesExW`, `FindFirstFileExW`/`FindNextFileW`/`FindClose`) need timestamps and
  Windows wildcard matching on the launch mount; they are the next lane E batch, with registry enumeration and
  time zones.
