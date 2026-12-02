# Stage 411 · IMM32 input contexts

Run `npm run demo -- stage-411-imm-contexts --no-rebuild` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a
specific compiler. The Windows oracle is recorded in `oracle.json`. Re-record it on Windows x86 with
`STANDARDWASM_RECORD_ORACLE=1` after changing the fixture or the script.

Lane E of #329 (#354, decision 0122). WinForms reaches eight IMM32 entries. Since lane C's
cross-assembly decision 0107 (#346), they lower to typed imports:
- `ImmGetContext`, `ImmReleaseContext`
- `ImmCreateContext`, `ImmDestroyContext`, `ImmAssociateContext`
- `ImmGet/SetOpenStatus`, `ImmGet/SetConversionStatus`
- `ImmNotifyIME`

`demos/stage-74-executable-entry/imm-host.mjs` answers them with the launch's window state (lane C)
and the input-context model below.

The oracle creates two hidden `STATIC` windows, never shown, and runs a fixed script of 48 calls through
an ordinary fixture. Each call records its result and last error. Edge replays the same script through
the Stage 74 launch host on two guest windows of the launch's window state. Windows are compared by
name and input contexts by first-seen order (`ctx1`, `ctx2`, ...), since handle values differ.

What Windows 11 (en-US) answers, and the host reproduces:
- Every window of the thread shares one default input context, present but closed. Its conversion mode
  is 1 and its sentence mode 8. The setters change it for every window that uses it.
- `ImmReleaseContext` always succeeds.
- `ImmCreateContext` makes a distinct context in the same initial state. `ImmDestroyContext` destroys
  it once, then fails with error 6. It refuses the thread default with no error, and a NULL context
  gives error 6.
- `ImmAssociateContext` returns the previous context. Associating NULL makes `ImmGetContext` return
  NULL with no error.
- A context the host never issued gives error 6. A NULL context fails with no error, and the outputs
  stay untouched.
- Window 0 gives NULL with no error. A window that doesn't exist, or that was destroyed, gives NULL
  with error 1400.
- `ImmNotifyIME` completing or cancelling a composition string succeeds. An undefined action fails
  with no error.

The runner first checks, without compiling, that the other notification actions are explicit "not
modelled" errors, and that contexts belong to one launch.
