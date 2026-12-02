# Stage 414 · FormatMessageW system messages

Run `npm run demo -- stage-414-format-message --no-rebuild` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a
specific compiler. Evidence goes to `artifacts/format-message/run-*/results.json`.

Lane E of #329 (issue #274, decision 0127). CoreLib's `Interop.Kernel32.GetMessage` formats every
`Win32Exception` and `IOException` message with
`FormatMessageW(FROM_SYSTEM | IGNORE_INSERTS | ARGUMENT_ARRAY, NULL, id, 0, buffer, 256, NULL)`.
`demos/stage-74-executable-entry/kernel32-host.mjs` answers it from `system-messages.mjs`: Windows'
exact text for 38 system error codes, recorded once from Windows x86 with no UI, plus the ranges of ids
that have any message.

The fixture is an ordinary .NET Standard 2.0 library with CoreLib's flags. The x86 CLR oracle calls the
real kernel32:

| Case | Error codes |
| --- | --- |
| FileErrors | 2, 3, 5 |
| SharingErrors | 32, 80, 183 |
| ParameterErrors | 87, 122, 123 |
| NameErrors | 206, 161, 6 |
| SystemErrors | 8, 1, 0 |
| WindowErrors | 1400, 1460, 1223 |
| ResourceErrors | 1813, 1814, 14001 |
| FileFormatErrors | 1006, 995, `0x8007000E` |
| Failures | an id with no message = 0 and error 317; a 4-unit buffer = 0 and error 122 |

Each message is compared by length and text hash. The runner also checks, without compiling, that module
and string sources, allocated buffers, other languages, and ids Windows has a message for that weren't
recorded raise explicit errors. It then checks that the checked-in table still matches this Windows.

Re-record the table with `STANDARDWASM_RECORD_MESSAGES=1 npm run demo -- stage-414-format-message
--no-rebuild` after adding codes to the oracle's list.
