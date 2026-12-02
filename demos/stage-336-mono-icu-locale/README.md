# Stage 336 · Mono ICU locale membership

The linker preserves the original Mono IsPredefinedLocale managed wrapper, including its UTF-16 pin and Boolean conversion. The exact CoreLib P/Invoke is resolved through StandardWasm's existing typed native import. The executable host accepts an instance-local ICU provider via `platform.monoLocaleIcu`. Without a configured provider, the same missing-library thunk raises a managed exception.

The provider loads an isolated Wasm sidecar built from the runtime pack's original Microsoft globalization PAL and ICU archives. The chosen ICU data defines membership and fallback, so different published shards can legitimately return different answers. The guest supplies a bounded UTF-16 loan. The host copies only the units that the PAL reads into its own memory.

Use the stock .NET 10.0.10 browser-wasm Mono runtime pack and the matching Windows Emscripten SDK/cache packages (`Microsoft.NET.Runtime.Emscripten.3.1.56.Sdk.win-x64` and `Microsoft.NET.Runtime.Emscripten.3.1.56.Cache.win-x64`, version `10.0.10`). Run [build-icu.ps1](build-icu.ps1) with their `tools`, `tools/emscripten/cache` and Mono `runtimes/browser-wasm/native` paths, and `-OutputPath artifacts/icu-sidecar.wasm`. Set `STANDARDWASM_ICU_SIDECAR` to the compiled Wasm if it is elsewhere.

## The shared sidecar (#206)

The same sidecar serves the Mono line and the CoreCLR WinForms launch. [icu-exports.txt](icu-exports.txt) lists its exports: the globalization PAL entries both lines reach, the data installer, and `malloc`/`free`. The link adds `libicui18n.a`, which provides collation and date formatting. The browser-wasm PAL has no `IanaIdToWindowsId` or `WindowsIdToIanaId`, so the sidecar doesn't export them.

[icu-sidecar.mjs](../stage-74-executable-entry/icu-sidecar.mjs) exports `createIcuSidecar(module, icuData)`.
- **Setup.** It instantiates the sidecar with its own memory, installs the data through the PAL's static shim (`mono_wasm_load_icu_data`) and runs `GlobalizationNative_LoadICU`. Without the shim, `LoadICU` and `GetICUVersion` report 0.
- **Interface.** It returns `call(name, ...words)`, `alloc`, `free`, a `memory` getter, `version` and `exports`. `call` throws a `TypeError` for an entry the sidecar doesn't export, or for the wrong number of words.
- **Host imports.** The clock imports give realtime and monotonic nanoseconds. The file imports return EBADF, because the sidecar has no file system.

`mono-locale-host.mjs` now uses this factory. [check-sidecar.mjs](check-sidecar.mjs) runs in the Stage 336 runner and checks the following with the full `icudt.dat`:
- every listed export is present
- the ICU version (68.2.0.9 in the 10.0.10 pack)
- the `TypeError` cases
- invariant casing
- locale canonicalization
- linguistic and case-insensitive comparison through a sort handle
- memory growth

The sidecar is 1,399,556 bytes. With `icudt.dat` (1,526,128 bytes), a sidecar instance uses 17 MB of memory. Creating one takes under 3 ms in Node 24.19 once the module is compiled.

Set `STANDARDWASM_COMPILER_PATH` to the exact compiler image and run `npm run demo -- stage-336-mono-icu-locale`. The runner compiles the untouched Mono wrapper and an ordinary locale input DLL in Node and Edge, compares sixteen stock Mono outcomes for each ICU profile, compares eight common x86 CLR outcomes, and checks the missing-provider and guest memory boundaries. A separate unchanged Mono framework probe reaches the original CultureData.InitIcuCultureDataCore dependency.

[Microsoft .NET 10.0.10 globalization PAL](https://github.com/dotnet/runtime/blob/v10.0.10/src/native/libs/System.Globalization.Native/pal_locale.c)
