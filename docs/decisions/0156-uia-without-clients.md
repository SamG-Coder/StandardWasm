# 0156 · UI Automation entries without clients

Status: proposed by lane E of #329, Stage 492. It extends decision 0150, under which a launch has no UI Automation clients
and `UiaClientsAreListening` is FALSE. The entries come from lane F's interaction capture (#474):
`UiaRaiseAutomationPropertyChangedEvent` (bound when text changes), plus `UiaReturnRawElementProvider`, `UiaDisconnectProvider`
and `UiaHostProviderFromHwnd` (bound when a window closes).

## Decision

A launch hands out no UIA providers, so each entry answers Windows' recorded codes for the null inputs and diagnoses the rest:
- **`UiaReturnRawElementProvider(hwnd, wParam, lParam, NULL)`:** with `lParam` 0, WinForms' release when a window closes,
  it returns 0, for any window. With `UiaRootObjectId` it returns `E_INVALIDARG`. Any other object id, or a non-null
  provider, is diagnosed.
- **`UiaDisconnectProvider(NULL)`:** `E_INVALIDARG`. A provider is diagnosed.
- **`UiaHostProviderFromHwnd`:** a null output is `E_INVALIDARG`, and window 0 is `E_INVALIDARG` with the output cleared. A
  live window's host provider is diagnosed: a launch has no UIA host providers.
- **`UiaRaiseAutomationPropertyChangedEvent(NULL, …)`:** `E_INVALIDARG`. A provider is diagnosed; WinForms raises property
  events only when `UiaClientsAreListening` reports a client.

## Verification

Stage 492 replays 6 operations recorded on Windows x86 with a hidden window on an STA thread, and all 6 match.
`UiaRaiseAutomationPropertyChangedEvent` passes two VARIANTs by value. The compiler lowers only one-word structs across a
native import (decision 0107), so a compiled call to it is a located compiler diagnostic, and its recorded answer is checked on
the host only. That gap is reported on #329.
