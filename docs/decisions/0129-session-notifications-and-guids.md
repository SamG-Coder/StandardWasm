# 0129 · Session notifications and GUIDs

Status: proposed by lane E of #329 (issue #274), Stage 415. It builds on decisions 0083 and 0113 and on
lane C's window state.

## Problem

Two unowned reached entries:
- **WTSAPI32 `WTSUnRegisterSessionNotification`** (about 1,300 dependents). WinForms' `SystemEvents`
  unregisters its windows from terminal-services session-change notifications.
- **OLE32 `CoCreateGuid`.** `Guid.NewGuid` uses it on Windows.

## Decision

- **Sessions:** a browser launch has one session that never changes. `wtsapi-host.mjs` keeps the
  registration bookkeeping Windows exposes, so a registered window never receives
  `WM_WTSSESSION_CHANGE`. Stage 415 records these rules on Windows:
  - Registering a live window succeeds with `NOTIFY_FOR_THIS_SESSION` or `NOTIFY_FOR_ALL_SESSIONS`.
    Other flags are diagnosed.
  - Window 0, or a window that no longer exists, gives `ERROR_INVALID_PARAMETER` (87), for both
    register and unregister.
  - Unregistering a live window that isn't registered gives `ERROR_FILE_NOT_FOUND` (2), including a
    second unregister.

  Window liveness comes from lane C's `windows.hasWindow`.
- **GUIDs:** `CoCreateGuid` writes a random version 4 GUID with the RFC 4122 variant, as Windows does,
  from `crypto.getRandomValues`. A null output is `E_INVALIDARG`. Stage 415 compares the shape, not the
  value: the HRESULT, version nibble and variant bits, that two GUIDs differ, and the null case. The
  runner also checks 64 host GUIDs for shape and uniqueness.
