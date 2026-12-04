using System.Reflection;
using System.Windows.Forms.VisualStyles;

namespace VisualStylesState;

// Stage 853 (#232, lane C3b): which paint path WinForms chooses. ReferenceForm (Stage 72) starts with
// ApplicationConfiguration.Initialize, which calls Application.EnableVisualStyles. Buttons, check boxes and other
// themed controls then draw through uxtheme only when Application.RenderWithVisualStyles is true; otherwise they
// take the classic ControlPaint path (DrawFrameControl). This app creates no window: it reports the decision and
// each of its inputs as bits of the exit code, so the Windows x86 run and the Edge run can be compared.
internal static class Program
{
    [STAThread]
    private static int Main()
    {
        ApplicationConfiguration.Initialize();
        int bits = 0;
        if (Application.UseVisualStyles) bits |= 1;                          // EnableVisualStyles' activation context
        if (VisualStyleInformation.IsSupportedByOS) bits |= 2;
        if (VisualStyleInformation.IsEnabledByUser) bits |= 4;               // IsAppThemed
        if (VisualStyleRenderer.IsSupported) bits |= 8;
        if (Application.RenderWithVisualStyles) bits |= 16;                  // the themed paint path
        bits |= (int)Application.VisualStyleState << 5;                      // GetThemeAppProperties, 2 bits
        if (VisualStyleRenderer.IsElementDefined(VisualStyleElement.Button.PushButton.Default)) bits |= 128;
        if (VisualStyleRenderer.IsElementDefined(VisualStyleElement.Button.CheckBox.UncheckedNormal)) bits |= 256;
        // EnableVisualStyles' own inputs: GetModuleHandle(typeof(Application).Module.Name) picks the module-resource
        // activation context (manifest resource 2); without a module handle it reads the embedded XPThemes manifest.
        Module module = typeof(Application).Module;
        if (module.Name == "System.Windows.Forms.dll") bits |= 512;
        using (Stream? manifest = module.Assembly.GetManifestResourceStream("System.Windows.Forms.XPThemes.manifest"))
        {
            if (manifest != null) bits |= 1024;
            if (manifest != null && manifest.Length > 0) bits |= 2048;
        }
        return bits;
    }

    private static unsafe nint ModuleHandle(string name)
    {
        fixed (char* text = name) return GetModuleHandleW(text);
    }

    [System.Runtime.InteropServices.DllImport("kernel32")]
    private static extern unsafe nint GetModuleHandleW(char* name);
}
