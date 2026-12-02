# 0127 · System messages for FormatMessageW

Status: proposed by lane E of #329 (issue #274), Stage 414. It builds on decision 0083 (typed native
imports) and decision 0113 (platform services).

## Problem

Every `Win32Exception` and `IOException` message on Windows comes from CoreLib's
`Interop.Kernel32.GetMessage`. That calls
`FormatMessageW(FROM_SYSTEM | IGNORE_INSERTS | ARGUMENT_ARRAY, NULL, id, 0, buffer, 256, NULL)`.
Lane A's #376 moved the WinForms whole-program stop into `GetMessage`. The stop itself is the
`stackalloc` span's pinnable reference, a compiler construct (#273/#275). Once that compiles, the host
has to answer `FormatMessageW` with Windows' exact text. A browser has no system message table.

## Decision

- **A recorded table.** `system-messages.mjs` holds Windows' exact `FormatMessageW` text, CR LF
  included, for a curated list of 38 system error codes. These are the file, sharing, parameter,
  path, resource, window, activation-context and out-of-memory errors the startup and CoreLib exception
  paths raise. It is recorded once from Windows x86 with no UI (Stage 414's oracle,
  `STANDARDWASM_RECORD_MESSAGES=1`), in the recording machine's UI language (en-US).
- **Which ids have any message.** The recording also lists, as ranges, the ids 0..20000 that have a
  system message at all, without their text. An id outside those ranges returns
  `ERROR_MR_MID_NOT_FOUND` (317), as Windows does. An id inside them that wasn't recorded throws a
  host error naming the id, so a real Windows message is never reported as missing.
- **Windows' buffer rule.** The text plus its NUL must fit. A shorter buffer returns 0 with
  `ERROR_INSUFFICIENT_BUFFER` (122), and the return value excludes the NUL.
- **Not modelled, diagnosed:** `FROM_HMODULE`, `FROM_STRING`, `ALLOCATE_BUFFER`, line-width
  formatting, and any language other than the default.

## Verification

Stage 414 compares the following with the real kernel32 through the x86 CLR in Edge:
- 24 messages, by length and text hash
- an id Windows has no message for (317)
- a short buffer (122)

The runner also checks that the checked-in table still matches the Windows it runs on.

## Limitations

- Only the recorded UI language. A Windows in another language, or a browser launch that wants
  localized messages, needs a recording per language.
- Messages from other modules (`FROM_HMODULE`, for example WinINet or COM error strings) aren't
  carried.
