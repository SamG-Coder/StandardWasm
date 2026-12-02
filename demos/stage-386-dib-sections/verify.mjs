import { runGdiStage } from "../stage-380-gdi-device-contexts/gdi-stage.mjs";

// Stage 386 (lane D of #329): DIB sections in guest memory, the GetDIBits format query and
// GetNearestColor, compared with the x86 CLR on Windows bit for bit.
await runGdiStage({
    stage: "stage-386-dib-sections",
    fixture: "Fixture",
    assemblyFile: "GdiDibFixture.dll",
    summary: "top-down and bottom-up 32-bpp DIB sections in BI_RGB and BI_BITFIELDS, GDI drawing seen in their memory and " +
        "direct writes seen by GDI, GetObject BITMAP/DIBSECTION, the BufferedGraphicsContext format query, DIB blits and " +
        "text, and GetNearestColor"
});
