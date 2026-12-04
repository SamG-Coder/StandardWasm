# Stage 852: ReferenceForm's paint path

Issue #232, lane C3b (Claude). This stage finds the paint path's stops before the full WinForms app reaches them.

[App/](App/Program.cs) is a small WinForms executable. It compiles [Stage 72](../stage-72-winforms-windows-reference/README.md)'s
`ReferenceForm` unchanged: a Form, a TableLayoutPanel, two Labels, a TextBox and a Button, with the caption resource.
It then:

- shows the form, which creates every control's window;
- pumps the queue once (`Application.DoEvents`), which delivers `WM_PAINT` to the form and its children;
- reads the form's client pixels back through `GetDC`, `BitBlt` and `GetDIBits`, and the child windows through
  `GetWindow`, `GetWindowRect` and `GetWindowTextW`. This is the readback Stage 631's frame hook used to record the
  real app on Windows x86.

The exit code compares the readback with that recording,
[recorded/reference-frame.win-x86.json](../stage-631-reference-form-frame/recorded/reference-frame.win-x86.json):

| Exit code | Meaning |
| --- | --- |
| `0` | Every pixel, alpha included, matches, and so does every child window's rectangle and text. |
| `8 × pixels + windows` | The number of differing pixels, and of child windows (at most 7) whose rectangle or text differs. |
| `-1` | The recorded frame's size differs from the form's client area. |

Nothing runs on the Windows desktop: the reference is the existing recording. [verify.mjs](verify.mjs) builds the app
as a trapping build (decision 0180) with `npm run winforms:traps -- --app` and runs it in Edge through the Stage 74
host. Then it compares where the run got to with [expected.json](expected.json): the fired trap, or the exit code.
A run that gets further, or stops elsewhere, fails until `expected.json` records the new position. Each paint-path
stop is then found and routed in turn, until the exit code is 0.

```powershell
npm run demo -- stage-852-reference-form-paint --no-rebuild
```

The native trapping build takes about 6 minutes. Add `--pause-on-exceptions` to `winforms:traps` to see the frames
of every thrown exception.

## Stops so far

| Run | Stop | Owner |
| --- | --- | --- |
| 1 | `PInvoke.LoadLibraryEx` @IL_0009 | Lane D, Stage 840 (fixed) |
| 2 | `ManifestBasedResourceGroveler.GetManifestResourceStream` @IL_0002. `Control.CreateParams` failed to load comctl32 and threw `Win32Exception(SR.LoadDLLError)`. | Lane D, Stage 891 (comctl32 registered; fixed) |
| 3 | `GenericEqualityComparer<int>.Equals` @IL_0013, from `PropertyStore.GetValueOrDefault` → `Dictionary<int, Value>.TryGetValue` in the `Control` constructor | G4, Stage 823 (fixed) |
| 4 | `System.Value.GetValue<T>` @IL_0003, its `Value.TryGetValue<T>(out T)` instantiation, from the same `PropertyStore` read in `AdjustWindowRectExForControlDpi` | Open (the `Value.TryGetValue` rows) |
