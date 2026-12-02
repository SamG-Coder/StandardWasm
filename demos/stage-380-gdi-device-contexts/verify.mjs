import { runGdiStage } from "./gdi-stage.mjs";

// Stage 380 (issue #330, lane D of #329, decision 0116): the GDI device context model and object
// lifetime, compared between the x86 CLR on Windows and the browser host in Edge.
await runGdiStage({
    stage: "stage-380-gdi-device-contexts",
    fixture: "Fixture",
    assemblyFile: "GdiContextFixture.dll",
    // The host leaves gdi32!Ellipse unimplemented: EntryPointNotFoundException with CoreLib's
    // message "Unable to find an entry point named 'Ellipse' in DLL 'gdi32'." (59 characters).
    browserExpected: { UnimplementedEntry: "-59" },
    summary: "memory DCs, stock and created objects, deferred deletion, SaveDC/RestoreDC, origins, regions, clipping, " +
        "fonts, device caps, stale handles and a located EntryPointNotFoundException for gdi32!Ellipse"
});
