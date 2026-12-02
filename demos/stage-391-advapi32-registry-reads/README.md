# Stage 391 · ADVAPI32 registry reads

Run `npm run demo -- stage-391-advapi32-registry-reads` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test` has built the self-hosted compiler. Use
`STANDARDWASM_COMPILER_PATH` to test a specific compiler. Evidence goes to
`artifacts/advapi32-registry-reads/run-*/results.json`.

Lane E of #329 (issue #274, decision 0114). The unchanged WinForms startup reads the registry in
two places:

- `Application.GetSystemColorModeInternal`, reached from `Button`'s constructor, reads
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`, value `AppsUseLightTheme`.
- CoreLib `TimeZoneInfo`'s UTC zone reads
  `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones\UTC` for its display names.

`demos/stage-74-executable-entry/advapi-host.mjs` answers `RegOpenKeyExW`, `RegQueryValueExW` and
`RegCloseKey` from `browserRegistrySnapshot`, which holds exactly those keys. Their signatures are
the blittable ones CoreLib and `Microsoft.Win32.Registry` use, so the decision 0083 thunk lowers
them with no compiler change. The fixture is an ordinary .NET Standard 2.0 library. On the x86 CLR
it reads the real registry:

| Case | What it checks |
| --- | --- |
| UtcZoneNames | open with `KEY_READ`, `Std` and `Display` as `REG_SZ` with their byte sizes including the NUL |
| AppsUseLightTheme | `REG_DWORD`, 4 bytes, 0 or 1 (the value itself is the machine's choice) |
| CaseInsensitive | upper-case key path, mixed-case value name |
| Sizes | a size query without a buffer; a 10-byte buffer = `ERROR_MORE_DATA` with the needed size and type |
| Errors | missing key = 2 with a null output handle; missing value = 2 with type `REG_NONE`; a reserved pointer or a buffer without a size = 87 with the type untouched; a closed handle = 6 |
| PredefinedKeys | opening `HKLM` with an empty name returns `HKLM`; closing predefined keys succeeds |

The runner first checks, without compiling, that write access (`KEY_SET_VALUE`) is an explicit
"read-only browser registry snapshot" error, that a null output handle is an access violation,
and that the snapshot holds exactly the two startup keys.
