# Stage 412 · Launch culture names

Run `npm run demo -- stage-412-launch-culture-names --no-rebuild` on Windows with the .NET 10 SDK, the
x86 runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test
a specific compiler. Evidence goes to `artifacts/launch-culture-names/run-*/results.json`.

Lane E of #329 (issue #274, decision 0124). CoreLib makes two NLS queries for the launch culture even
in ICU mode:
- `GetLocaleInfoEx(LOCALE_NAME_USER_DEFAULT, LOCALE_SNAME)` for `CurrentCulture`.
- `GetUserPreferredUILanguages(MUI_LANGUAGE_NAME)` for `CurrentUICulture`.

`demos/stage-74-executable-entry/kernel32-host.mjs` answers them from the launch culture, which
defaults to the page's `navigator.language` and `navigator.languages`.

The fixture is an ordinary .NET Standard 2.0 library with CoreLib's declarations. The x86 CLR oracle
calls the real kernel32 and also records the machine's names. The runner gives the Edge launch those
names, so the comparison is exact:

| Case | What it checks |
| --- | --- |
| UserDefaultName | size query (units including NUL), read into 85 units, text hash, NUL termination, a 2-unit buffer = 0 with error 122 |
| PreferredUILanguages | size and count query without a buffer, read of the double-NUL list (text hash), a 1-unit buffer = FALSE with error 122 and the needed size written |

The runner first checks, without compiling, that other locale queries and flags raise explicit errors,
because ICU serves locale data, and that the default culture follows the page.
