# 0114 · A read-only browser registry snapshot

Status: proposed by lane E of #329 (issue #274), Stage 391. It builds on decision 0083 (typed
native imports) and decision 0113 (platform services registered per launch).

## Problem

The unchanged WinForms startup reads the Windows registry through ADVAPI32. A browser has no
registry. Answering every read with "not found" would silently change what Windows returns.
Answering with a generic emulation would invent keys nobody checked.

The census call graph shows two startup reads:
- `Application.GetSystemColorModeInternal` (reached from `Button`'s constructor) reads
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`, value `AppsUseLightTheme`.
- CoreLib `TimeZoneInfo`'s UTC zone reads
  `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones\UTC`.

`RegOpenKeyExW`, `RegQueryValueExW` and `RegCloseKey` have blittable signatures in both CoreLib
and `Microsoft.Win32.Registry`, so the decision 0083 thunk already lowers them.

## Decision

- **A documented snapshot.** `advapi-host.mjs` exports `browserRegistrySnapshot`, holding exactly
  the keys and values the startup reads, as an x86 process sees them on English (United States)
  Windows. `AppsUseLightTheme` is 1 (light). The UTC zone has `Std`, `Dlt` and `Display`. Its
  `MUI_*` indirect strings are left out, so CoreLib uses the plain strings, which are what
  `tzres.dll` resolves to. A launch may pass another snapshot (`createPlatformServices({ registry })`),
  for example one that follows the page's `prefers-color-scheme`.
- **Everything else is absent, as on Windows.** A key or value outside the snapshot is
  `ERROR_FILE_NOT_FOUND`, the documented result for a missing key. Ancestor keys exist, empty.
- **Read-only.** A `samDesired` with any bit beyond read access and the WOW64 view flags throws a
  "read-only browser registry snapshot" error. Pretending a write worked would lose data.
- **Windows' observable rules** (Stage 391 records them against the real registry):
  - Names are case-insensitive.
  - A failed open writes a null handle.
  - Opening a predefined key with an empty name returns that key, and closing a predefined key
    succeeds.
  - `RegQueryValueExW`: a non-null reserved pointer, or a buffer without a size, is
    `ERROR_INVALID_PARAMETER`, and a null `HKEY` is `ERROR_INVALID_HANDLE`, each with `*lpType`
    untouched. Past those checks, `*lpType` becomes `REG_NONE` first, so a stale handle
    (`ERROR_INVALID_HANDLE`) or a missing value reads back 0.
  - A size query without a buffer returns the size. A short buffer is `ERROR_MORE_DATA` with the
    needed size and the type.
  - `REG_SZ` data is UTF-16 with its terminating NUL.

## Limitations

- Only `REG_SZ` and `REG_DWORD` values exist in the snapshot. Enumeration (`RegEnumKeyExW`,
  `RegEnumValueW`), change notification and writes are not registered, so they raise the CLR's
  `EntryPointNotFoundException` (decision 0083).
- Reads that later startup stops reach extend the snapshot, each with a Stage 391 case against the
  real registry.
