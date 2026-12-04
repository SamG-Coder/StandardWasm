import { runGdiStage } from "../stage-380-gdi-device-contexts/gdi-stage.mjs";

// Stage 674 (lane C2 of #329, decision 0112's DrawTextExW amendment): WinForms' PInvoke.DrawTextEx pins a
// ReadOnlySpan<char> and passes it through PWSTR to user32!DrawTextExW. The pin is a read-only copy of a managed
// view, or a native view's own address. DrawTextExW writes lpchText only under DT_MODIFYSTRING, so a managed view
// traps on that bit (the CLR would have written the array); the kernel is expected to trap in the browser.
await runGdiStage({
    stage: "stage-674-guarded-native-text-inputs",
    fixture: "Fixture",
    assemblyFile: "GuardedTextInputs.dll",
    framework: "netstandard2.1",
    browserExpected: { ManagedViewModifyString: "threw RuntimeError: unreachable" },
    summary: "read-only span pins over strings, slices and arrays lent to DrawTextExW through PWSTR, DT_CALCRECT, " +
        "an ellipsis without DT_MODIFYSTRING, and DT_MODIFYSTRING on a native view; " +
        "DT_MODIFYSTRING on a managed view traps"
});
