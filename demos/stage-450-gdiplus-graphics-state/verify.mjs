import { runGdiPlusStage } from "./gdiplus-stage.mjs";

// Stage 450 (lane D2 of #329, decision 0135): GDI+ startup, object lifetime, graphics state,
// transforms, regions and clipping, compared between Windows and Edge.
await runGdiPlusStage({
    stage: "stage-450-gdiplus-graphics-state",
    fixture: "Fixture",
    assemblyFile: "GdiPlusStateFixture.dll",
    summary: "GdiplusStartup versions and refcounts, object lifetime statuses, graphics modes, matrices and world/page " +
        "transforms, Save/Restore, the HDC snapshot and GetDC busy state, region algebra and bounds, HRGN export, clips and Clear"
});
