using System.Runtime.InteropServices;
using System.Text.Json;

// Captures the GDI+ font-family design metrics the browser host needs (lane D2 of #329, decision
// 0149, Stage 485): for each face, the canonical family name and, per FontStyle (regular, bold,
// italic, bold italic), whether the style is available and its em height, cell ascent, cell
// descent and line spacing in design units. Lane D's GDI+ text reads the same table.
// Run on Windows (x86):
//   dotnet build -c Release tools/GdiPlusFontFamilies
//   "C:/Program Files (x86)/dotnet/dotnet.exe" tools/GdiPlusFontFamilies/bin/Release/net10.0/GdiPlusFontFamilies.dll <output.json>
// The output is demos/stage-74-executable-entry/gdiplus-font-families.json. It records the Windows
// build, so a regeneration on another release shows in review. It uses
// only GDI+'s public flat API and draws nothing.
if (args.Length != 1) throw new ArgumentException("usage: GdiPlusFontFamilies <output.json>");
string[] faces = { "Segoe UI", "Microsoft Sans Serif", "Tahoma", "Arial", "Times New Roman", "Courier New" };
unsafe
{
    var input = new Native.StartupInput { Version = 1 };
    IntPtr token;
    if (Native.GdiplusStartup(&token, &input, IntPtr.Zero) != 0) throw new InvalidOperationException("GdiplusStartup failed");
    var families = new SortedDictionary<string, object>();
    foreach (string face in faces)
    {
        IntPtr family;
        int status = Native.GdipCreateFontFamilyFromName(face, IntPtr.Zero, &family);
        if (status != 0) throw new InvalidOperationException(face + ": GdipCreateFontFamilyFromName " + status);
        var name = new char[32];
        fixed (char* p = name) Native.GdipGetFamilyName(family, p, 0);
        var styles = new SortedDictionary<int, object>();
        for (int style = 0; style < 4; style++)
        {
            int available, em, ascent, descent, spacing;
            Native.GdipIsStyleAvailable(family, style, &available);
            if (available == 0) { styles[style] = null; continue; }
            Native.GdipGetEmHeight(family, style, &em);
            Native.GdipGetCellAscent(family, style, &ascent);
            Native.GdipGetCellDescent(family, style, &descent);
            Native.GdipGetLineSpacing(family, style, &spacing);
            styles[style] = new { emHeight = em, cellAscent = ascent, cellDescent = descent, lineSpacing = spacing };
        }
        Native.GdipDeleteFontFamily(family);
        families[face] = new { name = new string(name).TrimEnd('\0'), styles };
    }
    Native.GdiplusShutdown(token);
    File.WriteAllText(args[0], JsonSerializer.Serialize(new
    {
        source = "tools/GdiPlusFontFamilies (decision 0149)",
        windows = Environment.OSVersion.Version.ToString(),
        families
    }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
}

static unsafe class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct StartupInput { public int Version; public IntPtr Callback; public int SuppressBackground, SuppressCodecs; }
    [DllImport("gdiplus")] public static extern int GdiplusStartup(IntPtr* token, StartupInput* input, IntPtr output);
    [DllImport("gdiplus")] public static extern void GdiplusShutdown(IntPtr token);
    [DllImport("gdiplus", CharSet = CharSet.Unicode)] public static extern int GdipCreateFontFamilyFromName(string name, IntPtr collection, IntPtr* family);
    [DllImport("gdiplus")] public static extern int GdipDeleteFontFamily(IntPtr family);
    [DllImport("gdiplus")] public static extern int GdipGetFamilyName(IntPtr family, char* name, short language);
    [DllImport("gdiplus")] public static extern int GdipIsStyleAvailable(IntPtr family, int style, int* available);
    [DllImport("gdiplus")] public static extern int GdipGetEmHeight(IntPtr family, int style, int* value);
    [DllImport("gdiplus")] public static extern int GdipGetCellAscent(IntPtr family, int style, int* value);
    [DllImport("gdiplus")] public static extern int GdipGetCellDescent(IntPtr family, int style, int* value);
    [DllImport("gdiplus")] public static extern int GdipGetLineSpacing(IntPtr family, int style, int* value);
}
