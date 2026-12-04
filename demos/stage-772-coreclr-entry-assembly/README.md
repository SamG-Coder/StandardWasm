# Stage 772 — CoreCLR entry assembly

Stage 238 recognized Mono's `Assembly.GetEntryAssemblyNative` leaf. CoreCLR's CoreLib (the one the
WinForms build bundles) instead calls `static RuntimeAssembly GetEntryAssemblyInternal()`, whose body
fills a local through the `GetEntryAssemblyNative` QCall with `ObjectHandleOnStack.Create(ref local)`.
That `ldloca` was a located -2 (#232's startup row `Assembly.GetEntryAssemblyInternal @2`).

The call to `GetEntryAssemblyInternal` now reads the same canonical entry-assembly descriptor as
Mono's leaf (decision 0076's descriptor): the bundle's first image's managed entry point's assembly,
or null when it has none.

The fixture is Stage 238's executable and dependency, compiled against the x86 CoreCLR CoreLib:
- **DefaultEntry:** the entry assembly is the executable, seen from it and from the dependency.
- **OverrideAndRestore:** `SetEntryAssembly` to the dependency, then back.
- **ExplicitNull:** an explicit null override, then restored.

```powershell
npm run demo -- stage-772-coreclr-entry-assembly
```
