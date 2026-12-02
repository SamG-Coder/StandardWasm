import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 483 (lane D2 of #329, decision 0139 addendum, #417): the shared system icons, compared
// between Windows and Edge. Kernels draw into memory DCs only.
await runGdiPlusStage({
    stage: "stage-483-system-icons",
    fixture: "Fixture",
    assemblyFile: "SystemIconFixture.dll",
    summary: "LoadIconW(NULL, IDI_*) shared handles and errors, LoadImageW(NULL, ..., LR_SHARED), shared icons surviving " +
        "DestroyIcon, GetIconInfo pixels and masks, DrawIconEx of every system icon and GdipCreateBitmapFromHICON"
});
