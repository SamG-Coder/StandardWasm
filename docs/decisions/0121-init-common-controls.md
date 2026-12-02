# 0121 · InitCommonControlsEx

Status: proposed by lane E of #329 (issue #274), Stage 410. It builds on decisions 0083 and 0107
(typed native imports, cross-assembly one-word values), 0119 and 0120 (the manifest file and its
activation context).

## Problem

WinForms calls COMCTL32 `InitCommonControlsEx` before it creates common controls, inside the Common
Controls 6 activation context that `EnableVisualStyles` activates. Since #346 its CsWin32 declaration
lowers to `native:COMCTL32.dll!InitCommonControlsEx`, so the host must answer it.

## Decision

- `comctl-host.mjs` validates the `INITCOMMONCONTROLSEX` and answers as Windows does (Stage 410):
  - `dwSize = 8` with only defined `ICC_*` bits (mask `0xFFFF`, zero included) returns TRUE.
  - Another size, or an undefined bit, returns FALSE.
  - The thread's last error is never changed.
  - A null request is the decision 0083 access violation.
- **Class registration stays with the window manager.** On Windows the call also registers the
  requested window classes. The launch's class registry belongs to lane C. Until it provides a common
  control class, a `CreateWindowEx` that names one is that registry's located diagnostic. Nothing
  pretends the class exists. `InitCommonControlsEx`'s own result doesn't depend on registration, so
  it is not a stub.

## Not decided here

IMM32: Windows 11 gives real, closed input contexts to real windows even after `ImmDisableIME(0)`.
There is no Windows "no IME" result to return. A per-window input-context model is #354.
