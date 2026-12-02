# Stage 382 · GDI text metrics

Run `npm run demo -- stage-382-gdi-text-metrics` on Windows with the .NET 10 SDK, the x86
runtime and Microsoft Edge, after `npm test`.

WinForms lays out text with GDI's hinted integer metrics. The kernels select fonts with
`CreateFontIndirectW` and compare every `GetTextMetricsW` field and seven
`GetTextExtentPoint32W` strings with Windows exactly. The strings cover ASCII, punctuation,
Latin-1 and Latin Extended-A letters, dashes, the ellipsis, quotes, € and ™. The fonts are:

- Segoe UI 9 pt at 96, 120, 144 and 192 DPI (em heights 12, 15, 18 and 24 px), and 6 pt
- Segoe UI bold, italic and bold italic, FW_DONTCARE, and a lower-case face name
- Microsoft Sans Serif 8.25 pt regular and bold, and Tahoma
- DEFAULT_GUI_FONT (`MS Shell Dlg`, substituted with Microsoft Sans Serif), including truncated
  and size-query GetTextFaceW calls
- the System font's metrics, plus text colors, background mode and text alignment

Browsers expose only unhinted fractional advances, which differ from GDI at these sizes. The host
therefore reads `demos/stage-74-executable-entry/gdi-font-metrics.json`, a Windows-captured
snapshot that `dotnet run --project tools/GdiFontMetrics -- <file>` regenerates. Fonts outside
the snapshot fall back to rounded browser measurement and are reported as approximations
(decision 0112).
