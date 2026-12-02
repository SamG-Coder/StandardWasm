import { runGdiStage } from "../stage-380-gdi-device-contexts/gdi-stage.mjs";

// Stage 382 (issue #330, lane D of #329, decision 0112): GDI text metrics and extents for the
// WinForms faces, compared exactly between Windows and Edge through the metrics snapshot.
await runGdiStage({
    stage: "stage-382-gdi-text-metrics",
    fixture: "Fixture",
    assemblyFile: "GdiTextFixture.dll",
    summary: "GetTextMetricsW and GetTextExtentPoint32W for Segoe UI 9 pt at 96-192 DPI, bold and italic, " +
        "Microsoft Sans Serif, Tahoma, DEFAULT_GUI_FONT substitution, the System font and text colors and modes"
});
