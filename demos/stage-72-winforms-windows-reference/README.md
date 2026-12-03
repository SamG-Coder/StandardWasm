# Stage 72 · Windows reference executable

Run `npm run demo -- stage-72-winforms-windows-reference` on Windows x64
with the .NET 10 SDK and Windows Desktop runtime.

The ordinary executable uses the stock Microsoft Form, TableLayoutPanel,
TextBox, Button and Label and reads an embedded resource. The runner publishes
the original apphost with companion files and a framework-dependent single-file
executable. It starts both on Windows and closes each normally. A separate
harness checks the same managed assembly's real form, captures the initial and
edited images, and records events, geometry, font and DPI.

Each run writes a fresh folder under `artifacts/winforms-windows-reference/`. It contains
both publish outputs, file hashes, SDK and runtime details, screenshots and a
static reference graph including resources, type forwards and P/Invoke
declarations. Static metadata does not establish which imports were executed
or how the CLR bound them. The application here is the Windows baseline for
the browser loader and framework work. The staged runner does not compile or
launch this executable in the browser.

## Trapping build in Edge (decision 0180)

`npm run winforms:traps` publishes this app and runs it in a hidden Edge page. The self-hosted
compiler (`artifacts/StandardWasm.Compiler.wasm`, or `STANDARDWASM_COMPILER_PATH`) builds it with
located run-time traps: every method it cannot compile becomes a trap instead of failing the build.
The run ends in one of three ways:
- startup finishes;
- a trap fires, named through the module's `\0trapMethod` export;
- the build stops at a -1 (or another non-trappable status).

The result goes to `artifacts/winforms-traps/report.html` (open it in a browser) and `report.json`.
`npm run winforms:traps -- --serve` also keeps the launcher page
(`http://127.0.0.1:5174/?run&traps`) open for an interactive run. The page takes the publish
folder and the framework DLLs. A trapping WinForms compile takes about 25 minutes in Edge.
