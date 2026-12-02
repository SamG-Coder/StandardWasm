# Stage 400 · WinForms reference traces and Edge replay

Stage 400 is the acceptance oracle for the WinForms lanes of #329. Each fixture is an ordinary,
unchanged WinForms executable that writes its lifecycle and input events to standard output as
JSON lines. The Windows reference traces in [traces/](traces/) were recorded once on Windows, from
both the x64 and the win-x86 apphost (win-x86 has wasm32's pointer width), and are fixed inputs.
By default the runner opens nothing on the desktop. It publishes each fixture, replays the publish
in Edge through the Stage 74 launcher, compares the result with the recorded trace, and writes a
gate summary to [results.md](results.md).

Run it on Windows with the .NET 10 SDK, the Windows Desktop runtime, the matching win-x86 runtimes
(as for Stage 74), Node and Microsoft Edge:

```
npm run demo -- stage-400-winforms-reference-traces --no-rebuild
```

The runner accepts these options:

- `--no-rebuild` reuses `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`. Without it, the runner first runs `npm test`.
- `--fixtures=Lifecycle,Button` runs a subset. Subset runs and `--windows-only` runs write their summary to the evidence directory, so the checked-in results.md always describes a full run.
- `--capture-windows` launches the real x64 and win-x86 apphosts, replays the scripts, and checks them against the recorded traces. Small topmost windows open on the desktop. Following the owner's direction on #329, it is opt-in and is only for re-recording.
- `--windows-only` (with `--capture-windows`) skips Edge.
- `--update-reference` (with `--capture-windows`) rewrites the recorded references.

Evidence goes to `artifacts/winforms-reference-traces/run-*/`. It holds each publish with its file
hashes, the Edge trace and `edge.json`. A `--capture-windows` run also stores the Windows trace,
`capture.json` and client-area screenshots. `results.json` records the Windows version, display
DPI, SDK, Windows Desktop runtime, Edge version, supplied framework and the hashes of the Segoe UI,
Tahoma and Microsoft Sans Serif font files. The recording used Windows 11 10.0.26300 at 96 DPI,
.NET SDK 10.0.302 and Windows Desktop 10.0.10.

## Fixtures

| Fixture | Covers |
| --- | --- |
| Lifecycle | Load, Shown, BeginInvoke, Timer, Paint, typing, Click, AcceptButton, Resize, FormClosing/FormClosed |
| Button, Label, TextBox, CheckBox, RadioButton, ComboBox | The first control matrix row |
| ListBox, ListView, TreeView, DataGridView | Lists, trees and grids, driven by keyboard and part clicks |
| MenuStrip, ToolStrip, StatusStrip | Tool strip items, F10 menu activation, checked items |
| TabControl, SplitContainer | Containers, tab headers, splitter moves |
| MessageBox, OpenFileDialog | Owned modal dialogs answered from the keyboard |

[fixtures.json](fixtures.json) lists them in run order. Each fixture directory holds the form and
its `script.json`. `Fixtures/Shared` holds the trace writer, the base form and `Main`, which every
fixture compiles into its own assembly. A publish therefore contains only the SDK's usual files.

## How the comparison works

[Decision 0115](../../docs/decisions/0115-winforms-trace-replay-contract.md) defines the trace
format, the input semantics and the comparison rules. In brief:

- Drivers wait for the fixture's idle point, the first `Timer` line, before sending input. Each script step names the trace event that confirms it arrived.
- The Windows driver ([WindowsCapture](WindowsCapture/Program.cs)) posts input messages. It does not activate the window or move the cursor.
- The Edge driver ([edge-replay.mjs](edge-replay.mjs)) sends CDP keyboard and mouse input to the window surface element.
- [trace-compare.mjs](trace-compare.mjs) ignores Paint order, sequence numbers and platform names. It reports the first divergence, then the gates: compiles, run, window, paints, trace.
- When recorded, the Windows runs matched the checked-in [traces](traces/) exactly: three consecutive x64 runs and two x86 runs on the capture machine.

Today the browser build stops before `Application.Run`. The driver reports the launcher state and
the compiler diagnostic, and marks the later gates as not reached. With the compiler that
[results.md](results.md) names, all 18 fixtures stop at `System.Windows.Forms.Application::Run` IL_0000 with status -4. That status means a missing
dependency (decision 0080) in the Stage 74 framework set. The trace writer itself compiles.

The Edge replay supplies the same Windows Desktop and CoreLib framework files that Stage 74
supplies for the Stage 72 app, plus `System.Console` and `System.Runtime.InteropServices`, which
the trace writer references. Set `STANDARDWASM_COMPILER_PATH` with `--no-rebuild` to test a
specific compiler build.

Run `node demos/stage-400-winforms-reference-traces/driver-check/verify-driver.mjs` to check the
replay half of the driver: its input, coordinate mapping, waits, capture and close paths. It runs
against [a mock launcher](driver-check/mock-launcher.html) that implements the decision 0115 hooks,
at 96 and 144 DPI. A deliberately altered reference must report its first divergence.

## Limitations

- The references are at 96 DPI (100%) only. No 150% recording is planned. The Edge replay uses the reference's DPI.
- Only the framework-dependent apphost publish is used. Stages 72 and 95 cover single-file intake.
- The Edge replay needs the page hooks in decision 0115 (stdout events, `data-win32-client`, `data-win32-close`), which no launcher provides yet.
- The ListView and TreeView scripts use only the keyboard, because those controls raise `MouseUp` from the real cursor position.
- The MenuStrip script opens menus by clicking them. Windows decides F10 and Alt menu activation from the real keyboard state, so posted F10 is unreliable.
- The OpenFileDialog script opens and cancels the dialog. When a file name is typed, the shell's asynchronous autocomplete changes what Enter does, so the script does not choose a file.
- Windows input is posted, not injected with `SendInput`. Hardware-only paths are not exercised: real cursor tracking, `WM_MOUSEMOVE` hover, IME and modifier-key state.
