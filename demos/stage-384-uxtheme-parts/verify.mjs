import { runGdiStage } from "../stage-380-gdi-device-contexts/gdi-stage.mjs";

// Stage 384 (lane D of #329, decision 0125): uxtheme. BUTTON parts drawn with DrawThemeBackground
// into memory DCs, and the theme queries WinForms makes, compared bit for bit with Windows through
// the Windows-captured Aero snapshot.
await runGdiStage({
    stage: "stage-384-uxtheme-parts",
    fixture: "Fixture",
    assemblyFile: "GdiThemeFixture.dll",
    browserExpected: {
        // The oracle is a console process without a Common Controls 6 activation context (FALSE);
        // the browser launch models the context EnableVisualStyles creates (TRUE), decision 0121.
        AppThemed: "1",
        // DrawThemeParentBackground needs the parent window's painting (lane C): a located
        // EntryPointNotFoundException.
        ParentBackground: "-9"
    },
    summary: "push buttons in six states and nine-grid sizes, check boxes and radio buttons in every state at, above " +
        "and below true size, tiled group box frames, clip rectangles, clip regions and origins, and theme queries"
});
