import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 483 (lane D2 of #329, decision 0139 parts 2a and 2b, #417): the shared system icons, and
// icons and cursors loaded from a module's resources, compared between Windows and Edge. Kernels
// draw into memory DCs only.
await runGdiPlusStage({
    stage: "stage-483-system-icons",
    fixture: "Fixture",
    assemblyFile: "SystemIconFixture.dll",
    browserExpected: {
        // Windows resamples the 32x32 image to 24x24; the host names the gap instead.
        ModuleIconResampling: "threw Error: StandardWasm user32!LoadImageW: resampling the module's 32x32 image to 24x24 is not implemented"
    },
    summary: "LoadIconW(NULL, IDI_*) shared handles and errors, LoadImageW(NULL, ..., LR_SHARED), shared icons surviving " +
        "DestroyIcon, GetIconInfo pixels and masks, DrawIconEx of every system icon and GdipCreateBitmapFromHICON; " +
        "LoadIconW/LoadImageW from the fixture's own resources (shared and unshared handles, ids, names and \"#n\", " +
        "image choice by size and depth, language fallback, cursors with hotspots, missing-resource errors, drawing) " +
        "and LookupIconIdFromDirectoryEx's size-against-depth scores for icon and cursor directories"
});
