# 0173 · Code page conversions

Status: proposed by lane E of #329, Stage 505. It builds on decision 0142 (the launch's code pages). `WideCharToMultiByte`
(1,375 reverse dependents in the census beyond the first idle) and `MultiByteToWideChar` convert text for ANSI marshalling and
CoreLib's Windows encodings.

## Decision

`code-page-host.mjs` converts between UTF-16 and the launch's code pages: UTF-8 (also CP_ACP, CP_OEMCP and CP_THREAD_ACP) and
the single-byte pages 1252, 437, 20127 and 28591. Every other page is `ERROR_INVALID_PARAMETER`, as an uninstalled page is.

- **UTF-8 encoding.** An unpaired surrogate becomes U+FFFD, or `ERROR_NO_UNICODE_TRANSLATION` with `WC_ERR_INVALID_CHARS`.
  As Windows x86 does, `WC_NO_BEST_FIT_CHARS`, `lpDefaultChar` and `lpUsedDefaultChar` are accepted; UTF-8 has no default
  character, so it is never used. (The documentation says they must be absent; Stage 505 records what Windows does.)
- **UTF-8 decoding.** Each invalid sequence becomes one U+FFFD by Windows' rule, which differs from WHATWG's maximal subpart:
  a lead byte whose second byte is a continuation byte outside the lead's own range (`E0 80..9F`, `ED A0..BF`,
  `F0 80..8F`, `F4 90..BF`) takes that byte into the same replacement. `MB_ERR_INVALID_CHARS` fails instead.
- **Single-byte pages.** The tables are Windows' own, read from `MultiByteToWideChar` and re-checked byte by byte by Stage
  505:
  - 1252's five undefined bytes decode to the C1 controls;
  - 20127 decodes a high byte with its top bit cleared and encodes only ASCII.

  Each UTF-16 unit maps on its own, so a surrogate pair a page lacks becomes two default characters. A character a page lacks
  becomes the default (`?` or `lpDefaultChar`) under `WC_NO_BEST_FIT_CHARS`.
- **Diagnosed:**
  - Windows' best-fit mapping, used without `WC_NO_BEST_FIT_CHARS`, isn't modelled, so it is a located error. CoreLib's ANSI
    marshalling uses the UTF-8 ANSI page and never needs it.
  - `WC_COMPOSITECHECK`, `MB_COMPOSITE` and `MB_USEGLYPHCHARS` are diagnosed too.
- **Buffers.** A zero output size returns the size needed; a short buffer is `ERROR_INSUFFICIENT_BUFFER`.

## Verification

Stage 505's five cases match the real kernel32 through the x86 CLR in Edge. Stages 416 and 390 still pass.
