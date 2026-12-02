import { runGdiPlusStage } from "../stage-450-gdiplus-graphics-state/gdiplus-stage.mjs";

// Stage 480 (lane D2 of #329, decision 0139): user32 icons and created cursors, compared between
// Windows and Edge. Kernels draw into 32-bpp memory DCs only.
await runGdiPlusStage({
    stage: "stage-480-icons",
    fixture: "Fixture",
    assemblyFile: "IconFixture.dll",
    summary: "CreateIconFromResourceEx for 1/4/8/24/32-bpp icon and cursor images, DrawIconEx in DI_IMAGE, DI_MASK and " +
        "DI_NORMAL (AND/XOR and alpha icons), stretching, origins and clips, icon lifetime and shared system cursors, " +
        "CopyImage and GdipCreateBitmapFromHICON"
});
