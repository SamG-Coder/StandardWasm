# Stage 416 · Startup native entries

Run `npm run demo -- stage-416-startup-entries --no-rebuild` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a
specific compiler. The Windows oracle is recorded in `oracle.json`. Re-record it on Windows x86 with
`STANDARDWASM_RECORD_ORACLE=1` after changing the fixture or the script. The runner sets
`DOTNET_PROCESSOR_COUNT=1`, so the CLR runs with the launch's one processor.

Lane E of #329 (decision 0142). These are native entries that the WinForms census reaches near
`Program.Main`, answered by the Stage 74 launch hosts:
- `Environment.ProcessorCount` through the QCall `Environment_GetProcessorCount` (`kernel32-host.mjs`).
- `Thread.IsBackground` through the QCalls `ThreadNative_GetIsBackground` and `ThreadNative_SetIsBackground` (`kernel32-host.mjs`).
- KERNEL32 `GetCPInfo`, behind `Marshal.SystemMaxDBCSCharSize` (`kernel32-host.mjs`).
- OLE32 `PropVariantClear`, behind WinForms' `VARIANT.Clear` (`ole-host.mjs`).
- SHLWAPI `SHAutoComplete`, behind `TextBox` and `ComboBox` shell auto-completion (`shell-host.mjs`).

The oracle runs a fixed script of 24 operations through an ordinary fixture. It uses an STA thread and
one hidden `EDIT` window, which is never shown. Edge compiles the same fixture and replays the script
through the launch host on a guest window.

| Operation | Windows x86 result |
| --- | --- |
| `Environment.ProcessorCount` | 1 |
| `IsBackground`: initial, after `true`, after `false` | false, true, false |
| `GetCPInfo` 65001 | TRUE, MaxCharSize 4, default `?`, no lead bytes |
| `GetCPInfo` 1252, 437, 20127, 28591 | TRUE, MaxCharSize 1, default `?`, no lead bytes |
| `GetCPInfo` 1200, 12345 | FALSE, error 87 |
| `PropVariantClear` of VT_EMPTY, NULL, I4, R8, BOOL, I8 and FILETIME | S_OK, all 16 bytes zeroed |
| `PropVariantClear` of VARTYPE 0x7fff | `STG_E_INVALIDPARAMETER`, still zeroed |
| `PropVariantClear(NULL)` | S_OK |
| `SHAutoComplete` on window 0 | `E_INVALIDARG` |
| `SHAutoComplete` with URL history, URL MRU or both | S_OK, also after the window is destroyed |

Before compiling, the runner also checks the parts outside the script:
- `CP_ACP`, `CP_OEMCP` and `CP_THREAD_ACP` answer as UTF-8.
- `CP_MACCP` is not installed.
- A foreign thread handle is diagnosed.
- `PropVariantClear` of a type that owns memory or an interface is diagnosed.
- `SHAutoComplete` with file-system sources is diagnosed.
