# 0124 · The launch culture

Status: proposed by lane E of #329 (issue #274), Stage 412. It builds on decision 0113 (platform
services) and on the coordinator's choice of ICU for globalization (#329, decision 0123).

## Problem

CoreLib answers locale data from ICU, but two NLS queries remain on Windows even in ICU mode:
- `CultureInfo.CurrentCulture` starts from `GetLocaleInfoEx(LOCALE_NAME_USER_DEFAULT, LOCALE_SNAME)`,
  the user's default locale name.
- `CultureInfo.CurrentUICulture` starts from `GetUserPreferredUILanguages(MUI_LANGUAGE_NAME)`, the
  user's preferred UI languages.

About 17,600 reached methods depend on these paths in the WinForms startup. Both CoreLib declarations
lower.

## Decision

- **The launch culture** is `{ locale, uiLanguages }`. A launch can set it
  (`platform.culture` through `resource-host.mjs`). By default it is the page's
  `navigator.language` and `navigator.languages`, falling back to `en-US`, as the coordinator decided
  on #329. Stages pin it.
- `kernel32-host.mjs` answers the two queries with Windows' buffer protocol (Stage 412):
  - `GetLocaleInfoEx` with a zero length returns the size in units, including the NUL. A shorter
    buffer fails with `ERROR_INSUFFICIENT_BUFFER`.
  - `GetUserPreferredUILanguages` writes the language count and a double-NUL-terminated list. With no
    buffer it reports the size. With a short one it fails with `ERROR_INSUFFICIENT_BUFFER`, still
    reporting the size.
- **Only these two are NLS questions.** Any other `GetLocaleInfoEx` locale or type, and other
  `GetUserPreferredUILanguages` flags, throw a host error. ICU serves locale data (decision 0123), and
  answering it here from a second source would diverge from it.

## Verification

Stage 412 records the machine's own answers on Windows (this machine: `en-AU`, UI `en-US`). It then
gives the Edge launch those names as its culture, and compares the size queries, exact reads, short
buffers and errors, with the text compared by hash.
