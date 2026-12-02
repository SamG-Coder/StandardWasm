# Stage 413 · ICU globalization

Run `npm run demo -- stage-413-icu-globalization --no-rebuild` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after building the compiler and lane B's ICU sidecar. The runner reads the
sidecar from `STANDARDWASM_ICU_SIDECAR` (default `artifacts/icu-sidecar.wasm`) and the browser-wasm
`icudt.dat` from `STANDARDWASM_ICU_DATA` (default: the NuGet runtime pack).

Lane E of #329 (issue #206, decision 0123). `demos/stage-74-executable-entry/globalization-host.mjs`
answers CoreCLR's `System.Globalization.Native` entries from the ICU sidecar (ICU 68.2). One `Cases.cs`
runs in two places:
- **Edge:** through raw `DllImport("System.Globalization.Native")` declarations.
- **Windows (x86 CLR):** through CoreLib's internal `Interop.Globalization` methods, which use Windows'
  ICU (72.1).

The cases cover `en-US` locale names, string and number data, collation with sort handles, casing, and
normalization with IDNA. Text compares through FNV-1a hashes.

Every case must match Windows except three: `DisplayNames`, `LanguageNames` and `CountryNames`. The
browser-wasm `icudt.dat` has no language and region display-name tables, so ICU returns codes, such as
`en (US)` where Windows returns `English (United States)`. These are recorded profile differences, linked
to #392. Each must return exactly its recorded Edge value and still differ from Windows, so a fix fails
the stage until its entry is removed.
