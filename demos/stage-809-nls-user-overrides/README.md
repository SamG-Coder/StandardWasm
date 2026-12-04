# Stage 809: recorded NLS user-override locale data

Issue #232, lane C3b (Claude), decision 0234.

On Windows, CoreLib runs in ICU mode. It still reads the user default culture's number, currency, sign,
separator and grouping data from NLS: `CultureData.ShouldUseUserOverrideNlsData` sends these reads to
`GetLocaleInfoEx`. The culture app stopped at the first such read,
`GetLocaleInfoEx("en-US", LOCALE_SPOSITIVESIGN)`. In the browser, `kernel32-host.mjs` now answers these
calls from `demos/stage-74-executable-entry/nls-locale-data.mjs`, which was recorded on the reference
machine.

The fixture (`Fixture/UserOverrides.cs`) makes CoreLib's two call shapes, taken from its IL:

- **Strings:** `GetLocaleInfoEx(name, type, char[530], 530)` for every `LocaleStringData` and
  `LocaleGroupingData` value.
- **Numbers:** `GetLocaleInfoEx(name, type | LOCALE_RETURN_NUMBER, &int, 4)` for every `LocaleNumberData`
  value.
- **Buffer protocol:** size queries and one-unit buffers.

The oracle checks that the fixture's LCType lists equal the enums of the running CoreLib. Each case folds
every answer into one hash.

| Case | Covers |
| --- | --- |
| `Strings` | 37 distinct string and grouping LCTypes: text up to the NUL and returned count |
| `Numbers` | 19 number LCTypes: value and returned count |
| `Protocol` | size query and short buffer for a string (`LOCALE_SCURRENCY`) and a number (`LOCALE_IDIGITS`) |

The x86 CLR calls the real kernel32, and Edge runs the compiled fixture against the recorded table. All
three cases match. The runner also checks the host directly:

- A locale that was not recorded (en-GB) is a diagnosed error, never answered from en-US.
- So are an unrecorded LCType (`LOCALE_SDURATION`) and the `LOCALE_NOUSEROVERRIDE` flag.
- The user default answers only `LOCALE_SNAME`.

The reference machine's user default culture is en-AU. Windows applies user overrides only to the user
default locale, so the en-US answers recorded here carry no user customizations.

```powershell
npm run demo -- stage-809-nls-user-overrides --no-rebuild
```

To re-record the table (Windows x86, no UI), set `STANDARDWASM_RECORD_NLS=1` and run the same command.
