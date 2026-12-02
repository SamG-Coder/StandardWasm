# 0150 · Startup imports before the first idle

Status: proposed by lane E of #329, Stage 418. It builds on decisions 0083 (typed native imports), 0113
(launch platform services) and 0129 (OLE32 in a launch). The input is lane F's Stage 401 capture of the
unchanged reference app's imports up to its first `Application.Idle`.

## Problem

Stage 401 shows the reference app binding nine entries that no launch registry answered:
- `kernel32!SetConsoleCtrlHandler`, `GetStartupInfoW`;
- `ucrtbase!_aligned_malloc`;
- `ole32!CoCreateInstance`, `oleaut32!LoadRegTypeLib`;
- `oleacc!CreateStdAccessibleObject`, `LresultFromObject`;
- `uiautomationcore!UiaClientsAreListening`, `UiaRaiseAutomationEvent`.

`_aligned_malloc` is lane G's compiler-side allocator (decision 0138) and is not part of this decision.

## Decision

- **`SetConsoleCtrlHandler`** keeps Windows' handler list: a handler may be added more than once, each
  removal removes one, and removing one that isn't registered is `ERROR_INVALID_PARAMETER`. A null handler
  sets or clears the Ctrl+C ignore flag. A launch has no console, so no handler is ever called.
- **`GetStartupInfoW`** describes a plain launch, as `CreateProcessW` with a zeroed `STARTUPINFOW` gives:
  cb 68 and every other field zero. There is no `STARTF_USESHOWWINDOW`, so WinForms uses its default show
  state, and there are no inherited standard handles.
- **`CoCreateInstance` and `LoadRegTypeLib`** answer what Windows rejects without a registry lookup:
  - a null output is `E_INVALIDARG`;
  - `CLSID_NULL` / `GUID_NULL`, never registered, is `REGDB_E_CLASSNOTREG` / `TYPE_E_LIBNOTREGISTERED` with the output cleared.

  Any other class or library would need its COM server or type library. The call is a located error that
  names the GUID, so the next run shows which one the app needs.
- **Accessibility.** A launch has no assistive technology attached.
  - `UiaClientsAreListening` is FALSE, so WinForms raises no UI Automation events.
  - `CreateStdAccessibleObject` returns Windows' codes for a null output (`E_INVALIDARG`) and a null window (`E_FAIL`, output cleared).
  - `LresultFromObject` of a null object and `UiaRaiseAutomationEvent` with a null provider are `E_INVALIDARG`.

  Creating or marshalling an accessible object needs a COM object model of the window, so those calls are
  located errors.

## Semantic differences

Stage 418 records two profile differences. The runner requires the launch value and requires that it still
differs from Windows.
- **`GetStartupInfoW` `lpReserved`.** Windows points it, `lpDesktop` and `lpTitle` at process-lifetime
  strings. A launch has no such strings, so it leaves them null; the stage compares `lpReserved`.
- **`UiaClientsAreListening`.** On Windows, system components often listen, so it reports TRUE. A launch
  reports FALSE.

## Limitations

- No COM class or type library other than the null GUID is modelled.
- No MSAA or UI Automation object is created; a screen reader in the browser would need its own decision
  (ARIA mapping).
