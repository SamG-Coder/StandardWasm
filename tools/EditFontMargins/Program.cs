using System.Runtime.InteropServices;
using System.Text.Json;

// Records the margins Windows' EDIT class (comctl32 v6) gives itself on WM_SETFONT, for every font in
// lane D's font snapshot (gdi-font-metrics.json), for the browser host's EDIT class (decision 0167,
// Stage 521). Measured on Windows x86: the margins depend only on the font, not on the control's size.
// They come from the font's glyph bearings, which the font snapshot doesn't hold, so they are recorded
// rather than derived. The edits are never shown.
//
//   EditFontMargins <gdi-font-metrics.json> <edit-font-margins.json>
if (args.Length != 2) throw new ArgumentException("usage: EditFontMargins <gdi-font-metrics.json> <edit-font-margins.json>");
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4) throw new InvalidOperationException("Windows x86 is required.");

using var snapshot = JsonDocument.Parse(File.ReadAllText(args[0]));
var margins = new List<object>();
foreach (var font in snapshot.RootElement.GetProperty("fonts").EnumerateArray())
{
    string face = font.GetProperty("face").GetString()!;
    int weight = font.GetProperty("weight").GetInt32(), italic = font.GetProperty("italic").GetInt32(), height = font.GetProperty("height").GetInt32();
    // Default character set, as Font.ToLogFont produces for WinForms' default font (the snapshot's LOGFONT).
    var logFont = new Native.LogFont { Height = height, Weight = weight, Italic = (byte)italic, Charset = 1, FaceName = face };
    IntPtr handle = Native.CreateFontIndirectW(ref logFont);
    // ES_LEFT | ES_AUTOHSCROLL, hidden, without a parent.
    IntPtr edit = Native.CreateWindowExW(0, "EDIT", "", 0x80, 0, 0, 120, 23, 0, 0, 0, 0);
    if (handle == 0 || edit == 0) throw new InvalidOperationException("Could not create the font or the edit for " + face + " " + height);
    Native.SendMessageW(edit, 0x0030, handle, 0); // WM_SETFONT
    int packed = (int)Native.SendMessageW(edit, 0x00d4, 0, 0); // EM_GETMARGINS
    margins.Add(new { face, weight, italic, height, left = packed & 0xffff, right = (packed >> 16) & 0xffff });
    Native.DestroyWindow(edit);
    Native.DeleteObject(handle);
}

File.WriteAllText(args[1], JsonSerializer.Serialize(new
{
    source = "tools/EditFontMargins: EM_GETMARGINS after WM_SETFONT on a hidden comctl32 v6 EDIT",
    windows = Environment.OSVersion.VersionString,
    margins
}, new JsonSerializerOptions { WriteIndented = false }) + "\n");
Console.WriteLine("Wrote " + margins.Count + " edit margin records to " + args[1]);

static class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct LogFont
    {
        public int Height, Width, Escapement, Orientation, Weight;
        public byte Italic, Underline, StrikeOut, Charset, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FaceName;
    }

    [DllImport("gdi32", CharSet = CharSet.Unicode)] public static extern IntPtr CreateFontIndirectW(ref LogFont font);
    [DllImport("gdi32")] public static extern int DeleteObject(IntPtr value);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr CreateWindowExW(int extended, string kind, string name, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr module, IntPtr value);
    [DllImport("user32")] public static extern IntPtr SendMessageW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32")] public static extern int DestroyWindow(IntPtr hwnd);
}
