# Stage 492 · UI Automation at close

Run `npm run demo -- stage-492-uia-close --no-rebuild` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge,
after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a specific compiler. The Windows oracle is recorded in
`oracle.json`. Re-record it on Windows x86 with `STANDARDWASM_RECORD_ORACLE=1` after changing the fixture or the script.

Lane E of #329 (decision 0157). Lane F's interaction capture (#474) shows WinForms binding four UI Automation entries when
text changes and when a window closes. `accessibility-host.mjs` answers them for a launch with no UIA clients, consistent
with `UiaClientsAreListening` = FALSE (decision 0150).

The oracle runs a fixed script on an STA thread with one hidden `STATIC` window that is never shown. Edge compiles the same
fixture and replays the script through the launch host.

| Operation | Windows x86 result |
| --- | --- |
| `UiaReturnRawElementProvider(window, 0, 0, NULL)`: WinForms' release on close, for a live window and for window 0 | 0 |
| `UiaReturnRawElementProvider(window, 0, UiaRootObjectId, NULL)` | `E_INVALIDARG` |
| `UiaDisconnectProvider(NULL)` | `E_INVALIDARG` |
| `UiaHostProviderFromHwnd(0, &p)` | `E_INVALIDARG`, output cleared |
| `UiaHostProviderFromHwnd(window, NULL)` | `E_INVALIDARG` |

**Checked on the host only:** `UiaRaiseAutomationPropertyChangedEvent(NULL, …)` is `E_INVALIDARG` on Windows x86 (a recorded
probe). Its two VARIANT parameters are passed by value, which the compiler doesn't lower across a native import yet
(decision 0107), so the runner checks the host directly. The runner also checks that a real provider, a live window's host
provider, or a non-null provider to marshal is a located error.
