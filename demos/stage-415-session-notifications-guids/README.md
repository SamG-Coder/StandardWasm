# Stage 415 · Session notifications and GUIDs

Run `npm run demo -- stage-415-session-notifications-guids --no-rebuild` on Windows with the .NET 10 SDK,
the x86 runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test
a specific compiler. The Windows oracle is recorded in `oracle.json`. Re-record it on Windows x86 with
`STANDARDWASM_RECORD_ORACLE=1` after changing the fixture or the script.

Lane E of #329 (issue #274, decision 0129). The stage covers two unowned reached entries:
- WTSAPI32 `WTSUnRegisterSessionNotification`, which WinForms' `SystemEvents` calls, together with its
  register counterpart. `demos/stage-74-executable-entry/wtsapi-host.mjs` answers them.
- OLE32 `CoCreateGuid`, which `Guid.NewGuid` uses on Windows. `ole-host.mjs` answers it.

The oracle creates one hidden `STATIC` window, never shown, and runs a fixed script of 14 calls through an
ordinary fixture. It records each result and last error. Edge replays the script through the Stage 74
launch host on a guest window of the launch's window state.

| Operation | Windows x86 result |
| --- | --- |
| unregister window 0 | FALSE, error 87 |
| unregister a live window never registered | FALSE, error 2 |
| register (flags 0 or 1), then unregister | TRUE, TRUE |
| unregister again | FALSE, error 2 |
| register window 0 | FALSE, error 87 |
| `CoCreateGuid` shape | S_OK, version 4, variant `10` |
| two GUIDs; null output | different; `E_INVALIDARG` |
| after `DestroyWindow`: unregister, register | FALSE, error 87 |

The runner first checks, without compiling, that undefined registration flags are explicit errors, and
that 64 host GUIDs all have the version 4 shape and are distinct.
