# Stage 394 · Activation contexts from manifest files

Run `npm run demo -- stage-394-activation-context-files --no-rebuild` on Windows with the .NET 10
SDK, the x86 runtime and Microsoft Edge, after building the compiler. Use
`STANDARDWASM_COMPILER_PATH` to test a specific compiler. Evidence goes to
`artifacts/activation-context-files/run-*/results.json`.

Lane E of #329 (issue #274, decision 0120). Unchanged `Application.EnableVisualStyles` calls
`ThemingScope.CreateActivationContext(Stream)`, which does the following:

1. Writes the visual styles manifest to a temp file with
   `FileStream(path, CreateNew, ReadWrite, ReadWrite | Delete)` (Stage 393).
2. Calls `CreateActCtx` with only `cbSize` and `lpSource` set.
3. Deletes the file, and uses the context for the rest of the run.

The dedicated `CreateActCtxW` binding (`activation-context.mjs`) handled only the module-resource
form. It now also creates a context from a file in the launch's Win32 mount. The context keeps the
manifest text, so deleting the file afterwards changes nothing.

The fixture is an ordinary .NET Standard 2.0 library. It uses CsWin32's `HANDLE`/`BOOL` shapes for
the activation-context entries and CoreLib's file declarations to write the manifest. On the x86 CLR
the oracle runs each case in a fresh temp directory with the real kernel32. Edge runs each case
through the Stage 74 launch host (`resource-host.mjs`), so the dedicated bindings and the typed file
registry share one mount:

| Case | What it checks |
| --- | --- |
| FromManifestFile | the Common Controls 6 manifest: created with error 0, file deleted, then activate, `GetCurrentActCtx` returns it, deactivate |
| MissingFile | `ERROR_FILE_NOT_FOUND` (2) |
| NotAManifest | a file that is not XML: `ERROR_SXS_CANT_GEN_ACTCTX` (14001) |
| EmptyFile | `ERROR_FILE_INVALID` (1006) |

The runner first checks, without compiling, that XML the host can't classify (anything other than an
asm.v1 `<assembly manifestVersion="1.0">` manifest) is an explicit error, and that the file form
without a Win32 filesystem is `ERROR_NOT_SUPPORTED`.
