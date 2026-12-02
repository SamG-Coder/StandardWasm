# Stage 466 · ICU input pins

Run `npm run demo -- stage-466-icu-input-pins --no-rebuild` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after building the compiler and the ICU sidecar (Stage 336's `build-icu.ps1`).
This stage uses Stage 413's harness and its environment variables.

CoreLib's `CompareInfo.IcuStartsWith` pins its source and prefix spans with
`fixed (char* p = &MemoryMarshal.GetReference(span))` and passes both pointers to
`GlobalizationNative_StartsWith`. Decision 0112 allows that pin as a read-only frame copy only when the
pointer flows directly into an allowlisted `const UChar*` input of a `System.Globalization.Native` entry.
The allowlist covers `CompareString`, `IndexOf`, `LastIndexOf`, `StartsWith` and `EndsWith` (arguments 1
and 3) and `GetSortKey` (argument 1). It is keyed by the ImplMap module and entry, never by managed names.
A CoreLib `LibraryImport` wrapper is accepted when it passes its arguments through to such an entry.

`Cases.cs` runs in Edge through the fixture's `DllImport`s, which `globalization-host.mjs` answers from the
ICU sidecar. It runs on the Windows x86 CLR through CoreLib's `Interop.Globalization`, which uses Windows' ICU.

- **Prefixes** and **Suffixes:** `StartsWith` and `EndsWith`, ordinal and ignore-case, a miss, and an empty
  prefix or source.
- **Searches:** `IndexOf` and `LastIndexOf`, including a miss.
- **Comparisons:** `CompareString`, including ignore-case and an empty string.
- **Views:** a string slice that starts at offset 2, and a `stackalloc` view as source and as suffix.

- **NlsShape:** `CompareInfo.NlsCompareString`'s shape. It pins a locale name (whose address stays on the
  stack) and two spans and passes them to `kernel32.dll!CompareStringEx`. Windows answers it. The browser host
  leaves the NLS entry unregistered, so Edge raises a located `EntryPointNotFoundException`. The runner records
  that as a profile difference and requires the exact Edge value.

The other five results match the CLR.
