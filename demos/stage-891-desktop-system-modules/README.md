# Stage 891 · Desktop System32 modules (comctl32, uxtheme)

Lane D, #232. After Stage 890 fixed the `PInvoke.LoadLibraryEx` compile stop, the WinForms reference app's next
stop was a host gap. A desktop launch registered only kernel32 (GetTempPath) and user32 in the dynamic-library
registry (decision 0089). So `LoadLibraryExW("comctl32.dll")` returned NULL with ERROR_MOD_NOT_FOUND, and
`Control.CreateParams` throws `Win32Exception(LoadDLLError, "comctl32.dll")` when it does.

## What WinForms does (System.Windows.Forms 10.0.10 IL)

- `Control.get_CreateParams` calls `GetModuleHandle("comctl32.dll")`. If that misses, it calls `PInvoke.LoadComctl32(Application.StartupPath)`:
  - first `LoadLibraryEx(<StartupPath>\comctl32.dll, 0)`, a full path;
  - then `LoadLibraryFromSystemPathIfAvailable("comctl32.dll")`. That returns NULL unless `GetModuleHandle("kernel32.dll")` succeeds, then calls `LoadLibraryEx(name, LOAD_LIBRARY_SEARCH_SYSTEM32)`.
- `Application.InitializeComCtlSupportsVisualStyles` returns true at once when visual styles are on. Only with them off does it call `GetProcAddress(comctl32, "ImageList_WriteEx")`.

## The host change

- [desktop-system-modules.mjs](../stage-74-executable-entry/desktop-system-modules.mjs) registers `comctl32.dll` and `uxtheme.dll` for desktop launches. Each is loaded on demand: GetModuleHandleW finds it only after a LoadLibraryExW.
  - Neither has GetProcAddress exports. Their implemented functions (`comctl-host.mjs`, `uxtheme-host.mjs`) are decision 0083 registry entries, reached through P/Invoke bindings.
  - So GetProcAddress on either handle fails with ERROR_PROC_NOT_FOUND (127) rather than returning a stub.
  - For `ImageList_WriteEx` this is also what Windows answers. Without a visual-styles activation context, System32's comctl32 is version 5, which lacks that export. The x86 CLR oracle confirms it.
- [desktop-kernel32.mjs](../stage-74-executable-entry/desktop-kernel32.mjs) registers kernel32 as resident, because every Win32 process has it mapped.
- [dynamic-library-host.mjs](../stage-74-executable-entry/dynamic-library-host.mjs) accepts a registration with an empty export map.
- [launch.mjs](../stage-74-executable-entry/launch.mjs) calls both registrations for desktop launches.

## Kernels (`Probe`, CsWin32-shaped wrappers as WinForms declares them)

| Case | x86 CLR and Edge |
| --- | --- |
| `KernelMapped`: GetModuleHandle("kernel32.dll") is non-null | 1 |
| `StartupPathCopy`: a missing full-path comctl32.dll → 1000 + 126 | 1126 |
| `Comctl32`: System32 load gives a handle that GetModuleHandle then returns | 3 |
| `ImageListWriteEx`: GetProcAddress → NULL, 1000 + 127 | 1127 |
| `UxTheme`: System32 load gives a handle distinct from comctl32's | 3 |

`Probe.All` combines them: 13311261. The runner builds `All` in trapping mode and runs it in Edge with the same
services `launch.mjs` gives a desktop launch.

```
npm run demo -- stage-891-desktop-system-modules --no-rebuild
```

## Limits

- GetProcAddress does not yet reach the implemented comctl32 and uxtheme functions. A guest that takes their
  addresses gets NULL with 127, where Windows returns a function pointer.
- The reference app makes no such call (Stage 401's recording; the IL above).
