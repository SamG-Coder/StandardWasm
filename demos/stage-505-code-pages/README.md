# Stage 505 · Code page conversions

Run `npm run demo -- stage-505-code-pages --no-rebuild` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge,
after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a specific compiler.

Lane E of #329 (decision 0173). `code-page-host.mjs` answers `WideCharToMultiByte` and `MultiByteToWideChar` for the
launch's code pages (decision 0142): UTF-8, which is also CP_ACP, CP_OEMCP and CP_THREAD_ACP, plus 1252, 437, 20127 and 28591.
One `Cases.cs` runs on the Windows x86 CLR against the real kernel32 and in Edge.

| Case | Windows x86 result |
| --- | --- |
| `Utf8Encode` | `A é € 😀` is 10 bytes (11 with `-1`); the size query; a 5-byte buffer is `ERROR_INSUFFICIENT_BUFFER` |
| `Utf8Errors` | an unpaired surrogate encodes as U+FFFD; `WC_ERR_INVALID_CHARS` gives `ERROR_NO_UNICODE_TRANSLATION`; `lpDefaultChar` and `WC_NO_BEST_FIT_CHARS` are accepted for UTF-8; code page 12345 is `ERROR_INVALID_PARAMETER` |
| `Utf8Decode` | valid input; invalid sequences replaced by Windows' rule; `MB_ERR_INVALID_CHARS` fails; the sequences where Windows differs from WHATWG (`ED A0 80`, `E0 80 AF`, `F4 90 80 80`) |
| `SingleByteDecode` | all 256 bytes of 1252, 437, 20127 and 28591; a 10-character buffer is `ERROR_INSUFFICIENT_BUFFER` |
| `SingleByteEncode` | `A é € ─ Ā 😀` with `WC_NO_BEST_FIT_CHARS` to each page, with the default-used flag (a surrogate pair is two default characters); 1252 with `lpDefaultChar` `*` |

Without compiling, the runner also checks that best-fit mapping (no `WC_NO_BEST_FIT_CHARS`) and the composition flags are
located errors. It also checks that CP_ACP, CP_OEMCP and CP_THREAD_ACP decode as UTF-8. That isn't compared with Windows,
whose ANSI code page is the install's (1252 on the recording machine).
