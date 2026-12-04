# 0234 · Recorded NLS locale data for GetLocaleInfoEx

Status: proposed by Claude (lane C3b) on #232, Stage 809. It builds on decision 0124 (launch culture names)
and decision 0127 (recorded system messages), and follows the owner's direction: record the Windows NLS
user-override number data for the reference culture (en-US), exactly, with a missing locale diagnosed
rather than answered from fallback data.

## Problem

CoreLib on Windows runs in ICU mode, but for the user default culture it still reads number, currency,
sign, separator and grouping data from NLS. `CultureData.ShouldUseUserOverrideNlsData` routes
`GetLocaleInfoCoreUserOverride` to `NlsGetLocaleInfo`, which calls `GetLocaleInfoEx` by name. The culture
app's first such call is `GetLocaleInfoEx("en-US", LOCALE_SPOSITIVESIGN)` from
`CultureData.GetNFIValues`. A browser has no NLS.

## Decision

- **A recorded table.** `demos/stage-74-executable-entry/nls-locale-data.mjs` holds Windows' exact answers
  for each recorded locale. It covers every LCType CoreLib's `CultureData` can ask: the values of its
  `LocaleStringData`, `LocaleGroupingData` and `LocaleNumberData` enums, which Stage 809's oracle reads
  from the running CoreLib. The answers are the text, the `LOCALE_RETURN_NUMBER` value and its returned
  count, or the Win32 error. The table is recorded from Windows x86 with no UI
  (`STANDARDWASM_RECORD_NLS=1`), and the stage fails if the checked-in table no longer matches this
  Windows.
- **CoreLib's call shapes.** These come from CoreLib's IL. A string is read with
  `GetLocaleInfoEx(name, type, char[530], 530)` up to its NUL, and a number with
  `GetLocaleInfoEx(name, type | LOCALE_RETURN_NUMBER, &int, 4)`. The host follows Windows' buffer
  protocol for both: a zero count asks for the size, and a short buffer fails with
  `ERROR_INSUFFICIENT_BUFFER`.
- **Exact or diagnosed.** Locale names match without case, as Windows matches them. The following are
  host errors that name what is missing: a locale that was not recorded, an LCType or flag that was not
  recorded (including `LOCALE_NOUSEROVERRIDE`), and any user default (`NULL` name) query other than
  `LOCALE_SNAME`. No locale is answered from another's data. In particular, a launch whose culture is
  not en-US stops at its first NLS query.
- **Only en-US is recorded.** The reference machine's user default culture is en-AU. Windows applies
  user overrides only to the user default locale, so the recorded en-US answers are Windows' en-US
  data with no user customization. They are what `GetLocaleInfoEx("en-US", …)` returns on the
  reference machine, which is the call CoreLib makes for an en-US launch.

## Consequences

To support another launch culture, record its locale: add the name to Stage 809's oracle, then
re-record. Unrecorded LCTypes that a later CoreLib path asks for, such as calendar data, fail with a
named LCType until they are added to the recording.
