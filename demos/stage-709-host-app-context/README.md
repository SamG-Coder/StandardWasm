# Stage 709: Host AppContext properties

Run `npm run demo -- stage-709-host-app-context` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or
`STANDARDWASM_COMPILER_PATH`.

[Decision 0232](../../docs/decisions/0232-host-app-context-data.md): hostfxr sets `APP_CONTEXT_BASE_DIRECTORY`
before `Main`, so `AppContext.BaseDirectory` never reaches `GetBaseDirectoryCore`'s `Assembly.Location` fallback.
The combined WinForms run trapped there first. The stage-74 launcher now asks the compiler for
`"\0setAppContextData"` and sets the property through CoreLib's own `AppContext.SetData` before `run`.

`App/` is an ordinary net10.0 executable. Its exit code is `0x5000 + BaseDirectory.Length` when every check
holds, or a code below 0x100 that names the first failed check in `Program.cs`. The checks:

- `BaseDirectory` is non-empty, ends with the directory separator and is a drive path (`X:\`).
- `GetData("APP_CONTEXT_BASE_DIRECTORY")` is the same string, and a key the host never set is null.
- `SetData` replaces the property, as on the CLR, and restoring it restores `BaseDirectory`.
- `Path.Combine` resolves under it.

The runner publishes the app and runs it three ways:

- **Windows x86 CLR:** hostfxr's value is the publish folder with a trailing separator.
- **`runManagedEntry` in Node,** as a trapping launch (decision 0180), as a WinForms launch is. It supplies the
  x86 `System.Private.CoreLib` and `System.Runtime`, as Stage 148 does. The base directory is
  `C:\StandardWasm\App\` (decision 0097). With a platform `currentDirectory` of `S:\virtual\package` it is that
  directory with the separator.
- **The Edge launch page (`/?run&traps`),** which must report the same exit code as Node.

The module still contains `GetBaseDirectoryCore`'s located trap; the host property keeps it from running.

## Results

Windows x86 CLR 10.0.10, Node v24.19.0 and Edge 158.0.4370.45 all pass. Node and Edge exit with
`0x5000 + 20` (`C:\StandardWasm\App\`), and the override exits with `0x5000 + 19`.
