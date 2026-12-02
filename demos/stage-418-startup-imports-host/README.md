# Stage 418 · Startup imports before the first idle

Run `npm run demo -- stage-418-startup-imports-host --no-rebuild` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a specific
compiler. The Windows oracle is recorded in `oracle.json`. Re-record it on Windows x86 with
`STANDARDWASM_RECORD_ORACLE=1` after changing the fixture or the script.

Lane E of #329 (decision 0147). These are the native entries that lane F's Stage 401 capture shows the
unchanged WinForms reference app binding before its first idle, and that no launch registry answered:
- `kernel32!SetConsoleCtrlHandler` and `GetStartupInfoW` (`kernel32-host.mjs`).
- `ole32!CoCreateInstance` and `oleaut32!LoadRegTypeLib` (`ole-host.mjs`).
- `oleacc!CreateStdAccessibleObject`, `LresultFromObject`, `uiautomationcore!UiaClientsAreListening` and `UiaRaiseAutomationEvent` (`accessibility-host.mjs`).

`ucrtbase!_aligned_malloc`, also in the capture, is lane G's compiler-side allocator (decision 0138).

The oracle runs a fixed script of 19 operations through an ordinary fixture, on an STA thread with one hidden
`STATIC` window that is never shown. `GetStartupInfoW` is read in a child process started with a zeroed
`STARTUPINFOW`, as a plain launch. Edge compiles the same fixture and replays the script through the launch host.

| Operation | Windows x86 result |
| --- | --- |
| `SetConsoleCtrlHandler` add a handler twice, remove it twice | TRUE each time |
| remove it a third time | FALSE, error 87 |
| `SetConsoleCtrlHandler(NULL, TRUE/FALSE)` | TRUE |
| `GetStartupInfoW` of a plain launch | cb 68, no `STARTF_USESHOWWINDOW`, no reserved data |
| `CoCreateInstance(CLSID_NULL)` | `REGDB_E_CLASSNOTREG`, output cleared |
| `CoCreateInstance` with a null output | `E_INVALIDARG` |
| `LoadRegTypeLib(GUID_NULL)` | `TYPE_E_LIBNOTREGISTERED`, output cleared |
| `LoadRegTypeLib` with a null output | `E_INVALIDARG` |
| `CreateStdAccessibleObject` on window 0 | `E_FAIL`, output cleared |
| `CreateStdAccessibleObject` with a null output | `E_INVALIDARG` |
| `LresultFromObject` of a null object | `E_INVALIDARG` |
| `UiaRaiseAutomationEvent` with a null provider | `E_INVALIDARG` |

Two operations are **recorded profile differences**. Each must give exactly the launch value, and that value
must still differ from Windows, so a change on either side fails the stage:
- **`GetStartupInfoW` `lpReserved`:** Windows points it at a process-lifetime string, which a launch doesn't have, so it is null.
- **`UiaClientsAreListening`:** Windows reports TRUE when system components listen. A launch has no UI Automation client, so it reports FALSE, and WinForms raises no UIA events.

Without compiling, the runner also checks that other inputs are located errors that name the GUID or window:
- a CLSID other than `CLSID_NULL`, or a type library other than `GUID_NULL`;
- `CreateStdAccessibleObject` on a real window;
- `LresultFromObject` of an object;
- `UiaRaiseAutomationEvent` with a provider.
