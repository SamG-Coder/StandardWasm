# Stage 491 · Time zones

Run `npm run demo -- stage-491-time-zones --no-rebuild` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge,
after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a specific compiler.

Lane E of #329 (decision 0155). `time-zone-host.mjs` answers `GetDynamicTimeZoneInformation`, `GetTimeZoneInformation`
and `TzSpecificLocalTimeToSystemTime` for the launch's time zone, from Windows' own time zone data. That data is
`time-zones.json`, recorded by `tools/TimeZoneSnapshot`, which the registry snapshot also serves to CoreLib's
`TimeZoneInfo`.

The oracle runs on the x86 CLR in the machine's zone and records its Windows key, plus the IANA id Windows maps it to. Edge
runs with the page and the launch pinned to that IANA zone (`platform.timeZone`). The runner checks that
`time-zones.json` maps the IANA id back to the oracle's key.

| Case | Checks |
| --- | --- |
| `Dynamic` | the TIME_ZONE_ID now, the bias, standard and daylight biases, the key name and the standard and daylight names |
| `RuleDates` | the StandardDate and DaylightDate rules (month, day of week, week, hour) of the current year |
| `Legacy` | `GetTimeZoneInformation` agrees: id, bias, names |
| `Conversions` | `TzSpecificLocalTimeToSystemTime(NULL, …)` for mid-January, mid-July and late-March local times |
| `TransitionHours` | the same for the local hours around 2026's transitions in early April, early October and early November |

Recorded on Windows 10 Home 26H2 (build 26300.9974), zone AUS Eastern Standard Time (Australia/Sydney).
