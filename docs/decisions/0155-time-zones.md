# 0155 · Time zones from Windows' recorded data

Status: proposed by lane E of #329, Stage 491. It extends the launch registry snapshot (decisions 0113 and 0153). The
entries ranked next in the census beyond the first idle were `TzSpecificLocalTimeToSystemTime` (3,336 reverse
dependents), `GetDynamicTimeZoneInformation` (3,288) and `GetTimeZoneInformation` (147).

## Decision

- **Launch zone.** The launch's time zone is an IANA id: `platform.timeZone` when a stage pins one, otherwise the
  browser's `Intl.DateTimeFormat().resolvedOptions().timeZone`.
- **Mapping.** The IANA id maps to a Windows time zone key with CLDR windowsZones (territory 001), as Windows' own ICU
  answers `TimeZoneInfo.TryConvertIanaIdToWindowsId`. An IANA zone without a key is a located error, never approximated.
- **Data.** `demos/stage-74-executable-entry/time-zones.json` holds every key under
  `HKLMSOFTWAREMicrosoftWindows NTCurrentVersionTime Zones`, with its `Display`, `Std`, `Dlt`, `TZI` and
  `Dynamic DST` values. It also holds the IANA mapping for every id Node's ICU lists. `MUI_*` indirect strings are left
  out, as before for UTC. `tools/TimeZoneSnapshot` recorded it read-only and deterministically on **Windows 10 Home
  26H2, build 26300.9974**; re-run the tool to refresh it. The registry snapshot (`advapi-host.mjs`,
  now with REG_BINARY) serves every key, so CoreLib's `TimeZoneInfo` reads the same data it reads on Windows.
- **Entries:**
  - `GetDynamicTimeZoneInformation` and `GetTimeZoneInformation` fill the structures from the key's rules for the
    current year: its `Dynamic DST` entry clamped to `FirstEntry`..`LastEntry`, or its `TZI`.
  - The TIME_ZONE_ID comes from the current time against those rules: DaylightDate in local standard time, StandardDate
    in local daylight time; southern-hemisphere rules wrap the year.
  - `TzSpecificLocalTimeToSystemTime` with a null `TIME_ZONE_INFORMATION` converts with the rules of the local time's
    year. A time in the interval the clock skips converts as standard time; a time in the repeated interval converts as
    daylight time, as Windows does. An explicit structure is diagnosed.

## Verification

Stage 491 covers a fixed list of zones: UTC, Pacific, GMT (London), AUS Eastern, India (+5:30) and Lord Howe (a 30-minute
daylight shift). The x86 CLR oracle names each Windows key explicitly (`GetTimeZoneInformationForYear`,
`TzSpecificLocalTimeToSystemTimeEx`), so the recording uses no local zone. Edge runs each zone
pinned to its IANA id. All 18 cases match:
- rules and names;
- both seasons;
- the skipped and repeated intervals of the year's transitions.

Stages 390, 391 (its snapshot assertion now covers the time zone keys) and 392 pass.

## Limitations

- Only English (United States) display names are recorded, which suits the stages' en-US culture (decision 0124).
- The data reflects one Windows build. Time zone rule changes need a re-recording.
