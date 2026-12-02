# 0123 · CoreCLR System.Globalization.Native through the ICU sidecar

Status: proposed by lane E of #329 (#206). It builds on decision 0083 (typed native imports, `char*`
admitted in #364) and on lane B's ICU sidecar (Stage 336, `icu-sidecar.mjs`). The split was agreed on
#206.

## Problem

On Windows, .NET 10 CoreLib calls `GlobalizationNative_LoadICU` and then serves culture data,
comparison, casing, normalization and IDNA through `System.Globalization.Native`. The WinForms startup
reaches 30 of those entries; about 17,600 reached methods depend on them. The coordinator chose real
ICU in Wasm over a hand-written NLS emulation (#329), because NLS collation and casing tables can't be
written down faithfully.

## Decision

- **The sidecar does the work.** Lane B builds one Wasm sidecar from Microsoft's own globalization PAL
  and the stock browser-wasm ICU archives. It exports exactly the reached `GlobalizationNative_*`
  functions, plus `GetICUVersion`, `LoadICU`, `installIcuData`, `malloc` and `free`. It installs the
  full `icudt.dat` before `LoadICU`.
- **This registry only moves arguments.** `globalization-host.mjs` describes each entry's arguments,
  then copies them between the guest's memory 0 and the sidecar's memory around one call to the PAL
  function of the same name:
  - words
  - NUL-terminated UTF-16 or UTF-8 strings
  - counted UTF-16 inputs
  - counted UTF-16 or byte outputs
  - `int*` outputs
  - sort-handle outputs

  It rereads the sidecar's buffer after each allocation, because the sidecar's memory can grow, and
  returns every loan. Guest pointers are bounds-checked, as in decision 0083. No globalization logic
  lives in the registry.
- **Sort handles** are the sidecar's own pointers, accepted only if `GetSortHandle` issued them and
  `CloseSortHandle` hasn't closed them. Any other handle is diagnosed, so a guest value never reaches
  ICU as a pointer.
- **No sidecar, no library.** Without `platform.icu` the registry is empty. Every call is then the
  CLR's located `DllNotFoundException`, never a stub. With a sidecar, `LoadICU` returns what the
  sidecar's own `LoadICU` returned at installation.
- **Unmodelled entries are diagnosed:**
  - `EnumCalendarInfo` calls back into managed code for every entry, which needs decision 0098
    callback tokens.
  - `InitICUFunctions` binds an application-local ICU, which the sidecar replaces.
- **Culture** is `navigator.language` at launch, and stages are pinned to `en-US`. The kernel32
  `GetLocaleInfoEx(LOCALE_NAME_USER_DEFAULT, LOCALE_SNAME)` query that CoreLib still makes in ICU mode
  is a separate lane E step.

## Verification

- `demos/stage-74-executable-entry/verify-globalization-host.mjs` checks the marshalling contract
  against a stand-in sidecar. That covers copies both ways, NULL handling, handle issuing and
  validation, memory growth during a call, freed loans, bounds checks, the empty registry and the
  diagnosed entries.
- The Windows-compared ICU stage (culture data, comparison, casing and normalization for `en-US`
  against the x86 CLR on Windows, which uses ICU) comes once lane B's sidecar is built. That build
  needs the Emscripten SDK packages, which wait for the owner's OK. The data size and subset are
  recorded with it.
