# Stage 853: which paint path WinForms takes

Issue #232, lane C3b (Claude).

ReferenceForm (Stage 72) starts with `ApplicationConfiguration.Initialize`, which calls `Application.EnableVisualStyles`.
`Application.RenderWithVisualStyles` then decides how buttons, check boxes and other themed controls draw:
- **true:** through uxtheme (`OpenThemeData`, `DrawThemeBackground`, `DrawThemeParentBackground`, …);
- **false:** through the classic `ControlPaint` path (`DrawFrameControl`).

The recorded Windows frame (Stage 631) is the themed one.

[App/](App/Program.cs) creates no window. It reports the decision and each of its inputs as exit-code bits:

| Bit | Input |
| --- | --- |
| 1 | `Application.UseVisualStyles`: EnableVisualStyles created its activation context |
| 2, 4, 8 | `VisualStyleInformation.IsSupportedByOS`, `IsEnabledByUser` (`IsAppThemed`), `VisualStyleRenderer.IsSupported` |
| 16 | `Application.RenderWithVisualStyles` |
| 32, 64 | `Application.VisualStyleState` (`GetThemeAppProperties`) |
| 128, 256 | `Button.PushButton.Default` and `Button.CheckBox.UncheckedNormal` defined |
| 512 | `typeof(Application).Module.Name` is `System.Windows.Forms.dll` |
| 1024, 2048 | the `System.Windows.Forms.XPThemes.manifest` resource stream exists and is nonempty |

Windows x86 returns 4095, so every input is true. [verify.mjs](verify.mjs) runs the app on the x86 CLR, which opens no
window, then runs the same publish in Edge as a trapping build through the Stage 74 host. The two exit codes must be
equal.

## What the host got wrong

Edge first returned 494: `UseVisualStyles` and `RenderWithVisualStyles` were false, with nothing thrown. Themed
controls would therefore have painted classically, unlike the reference. There were two causes, both fixed here:

1. **`Module.Name` was `<Unknown>`.** `EnableVisualStyles` calls `GetModuleHandle(typeof(Application).Module.Name)`.
   If that finds System.Windows.Forms.dll, it creates the activation context from the DLL's manifest resource 2. The
   native trapping build (Stage 117 Census `--trap-entry`) packed a legacy bundle with no module origins. Per
   decision 0059, a bytes-only image's `Module.Name` is `<Unknown>`, so `GetModuleHandle` failed.
   - **Fix:** the trapping build's bundle now carries each assembly's file basename in decision 0059's module-origin
     (SMO1) format, as the launcher's own `packEntry` does. On Windows every one of those assemblies is loaded from
     its file.
2. **Embedded resources of other assemblies weren't found.** In a prebuilt (native) launch, the resource host indexed
   images in the launch's asset order, but the module's bundle owners follow Census's bundle order. So
   `Module.Assembly.GetManifestResourceStream("System.Windows.Forms.XPThemes.manifest")` searched a different
   assembly and returned null. That is `EnableVisualStyles`' fallback path, and it was a silent wrong answer.
   - **Fix:** `winforms:traps` serves the compiled `bundle.bin`, and the launch gives the resource host its images in
     owner order (`unpackBundleImages`).

```powershell
npm run demo -- stage-853-visual-styles-state --no-rebuild
```

The trapping build of this app takes about a minute.
