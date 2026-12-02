# Stage 491 · Time zones

Run `npm run demo -- stage-491-time-zones --no-rebuild` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge,
after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a specific compiler.

Lane E of #329 (decision 0155). `time-zone-host.mjs` answers `GetDynamicTimeZoneInformation`, `GetTimeZoneInformation`
and `TzSpecificLocalTimeToSystemTime` for the launch's time zone, from Windows' own time zone data. That data is
`time-zones.json`, recorded by `tools/TimeZoneSnapshot`, which the registry snapshot also serves to CoreLib's
`TimeZoneInfo`.

The stage covers a fixed list of zones: UTC, Pacific (America/Los_Angeles), GMT (Europe/London), AUS Eastern
(Australia/Sydney), India (Asia/Calcutta, +5:30) and Lord Howe (Australia/Lord_Howe, a 30-minute daylight shift).
- **Oracle:** on the x86 CLR, each Windows key is named explicitly (`GetTimeZoneInformationForYear`,
  `TzSpecificLocalTimeToSystemTimeEx`), so the recording neither uses nor records any local zone.
- **Edge:** each zone runs with the page and the launch pinned to its IANA id, and answers through the entries the WinForms
  census reaches. The runner checks that `time-zones.json` maps each IANA id to the key the oracle named.

| Case (per zone) | Checks |
| --- | --- |
| `Rules` | the bias, standard and daylight biases, the standard and daylight names, and the current year's rule months and weeks |
| `Seasons` | local noon in mid-January and mid-July to UTC |
| `Transitions` | local times in the skipped interval at the daylight start (converted as standard time) and in the repeated interval at the daylight end (converted as daylight time) |

All 18 cases match.
