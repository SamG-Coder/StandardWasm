# Stage 410 · InitCommonControlsEx

Run `npm run demo -- stage-410-common-controls-init --no-rebuild` on Windows with the .NET 10 SDK, the
x86 runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test
a specific compiler. Evidence goes to `artifacts/common-controls-init/run-*/results.json`.

Lane E of #329 (issue #274, decision 0121). WinForms calls COMCTL32 `InitCommonControlsEx` before it
creates common controls. Its CsWin32 declaration (`BOOL` from System.Private.Windows.Core) lowers
since lane C's cross-assembly decision 0107 (#346), so
`demos/stage-74-executable-entry/comctl-host.mjs` answers it.

The fixture first activates the Common Controls 6 context, as `EnableVisualStyles` does: it writes
the manifest to a file and uses `CreateActCtxW` with `lpSource` (Stages 393 and 394). It then calls
`InitCommonControlsEx` with the last error seeded to 5:

| Request | Windows x86 result |
| --- | --- |
| `{ 8, every defined ICC_* bit }`, `{ 8, ICC_LINK_CLASS }`, `{ 8, 0 }` | TRUE |
| `{ 12, ICC_WIN95_CLASSES }` | FALSE |
| `{ 8, 0x00010000 }` (undefined bit) | FALSE |
| last error after each | unchanged (5) |

On the x86 CLR the oracle runs in a fresh temp directory with the real DLLs. Edge runs the fixture
through the Stage 74 launch host. The runner first checks, without compiling, that a null request is
an access violation and that the last error is never touched.

Window class registration, the other half of `InitCommonControlsEx` on Windows, belongs to the
launch's window manager (lane C). An IMM32 model for real windows is #354.
