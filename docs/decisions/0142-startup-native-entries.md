# 0142 · Startup native entries

Status: proposed by lane E of #329, Stage 416. It builds on decisions 0083 (typed native imports), 0113
(launch platform services) and 0124 (launch culture).

## Problem

The WinForms census (main `0bd7f4c3`) ranks native entries by their distance from `Program.Main`. The
nearest ones assigned to lane E were not implemented:
- the QCalls `Environment_GetProcessorCount` and `ThreadNative_SetIsBackground` (with its getter);
- `kernel32!GetCPInfo`;
- `ole32!PropVariantClear`;
- `shlwapi!SHAutoComplete`;
- the QCalls `Monitor_Enter_Slowpath` and `Monitor_Exit_Slowpath`.

## Decision

- **One processor.** A launch runs managed code on one thread, so `Environment_GetProcessorCount` is 1.
  That is what the CLR reports under `DOTNET_PROCESSOR_COUNT=1`, and Stage 416 records its oracle that
  way. Spin limits and pool sizes then follow the CLR's single-processor paths.
- **Background flag.** `ThreadNative_GetIsBackground` and `ThreadNative_SetIsBackground` keep the launch
  thread's flag, which starts false, as on the CLR's main thread. The thread is identified by the
  current-thread binding's backing word (`CurrentThreadWasm.BackingMarker`). Any other handle is
  diagnosed.
- **Code pages.** A launch's ANSI, OEM and thread code pages (`CP_ACP`, `CP_OEMCP`, `CP_THREAD_ACP`) are
  UTF-8: browser text is Unicode, as under Windows' "UTF-8 for worldwide language support" setting.
  `GetCPInfo` answers UTF-8 (65001) and the single-byte pages 1252, 437, 20127 and 28591 as Windows does:
  MaxCharSize 4 or 1, default character `?`, no lead bytes. Every other code page, including
  `CP_MACCP`, is not installed in a launch and fails with `ERROR_INVALID_PARAMETER`, as an uninstalled
  code page does on Windows. When `GetACP` and `GetOEMCP` are added, they must return 65001 to agree.
- **`PropVariantClear`.** A null pointer is S_OK. A value type (VT_EMPTY through VT_UINT, VT_FILETIME)
  zeroes the 16-byte PROPVARIANT and returns S_OK. A base VARTYPE that Windows doesn't define, or the
  reserved flag, is zeroed and returns `STG_E_INVALIDPARAMETER`, as Windows does. Diagnosed until
  modelled:
  - types that own memory or an interface (BSTR, LPWSTR, BLOB, streams, CLSID and others);
  - the VECTOR, ARRAY and BYREF forms;
  - the remaining defined types (VARIANT, VOID, HRESULT, PTR, SAFEARRAY, ...).

  Freeing the owned types needs lane G's allocators and COM Release.
- **`SHAutoComplete`.** A null window is `E_INVALIDARG`. Otherwise Windows returns S_OK, even for a
  destroyed window. The URL sources (history and MRU) are a profile's browsing lists, which a launch
  doesn't have, so attaching them succeeds and offers nothing, as on a fresh Windows profile.
  File-system sources, including `SHACF_DEFAULT`, would have to list the launch's mounted files; they
  are diagnosed until that is modelled.
- **Monitor slow paths are not registry entries.** Their argument is an `ObjectHandleOnStack`, the
  address of a managed reference, which decision 0107 keeps from crossing to a host as a word. The
  compiler already lowers `Monitor.Enter` and `Monitor.Exit` call sites to its own Monitor import. The
  CoreLib bodies that reach the slow paths (`TryEnter` and the `Enter_Slowpath`/`Exit_Slowpath` helpers)
  belong to that lowering. They are routed to the compiler lanes on #329.

## Verification

Stage 416 replays a 24-operation script recorded on the Windows x86 CLR with a hidden `EDIT` window on an
STA thread. All 24 match in Edge. The runner also checks the diagnosed cases and the code-page aliases
without compiling.

## Limitations

- Code pages other than the five listed (for example 932 or 936) are reported as not installed, a profile
  difference from a Windows installation that has them.
- Auto-completion never shows suggestions: the URL lists are empty, and file-system sources are diagnosed.
