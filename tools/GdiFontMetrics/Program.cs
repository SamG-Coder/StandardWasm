using System.Runtime.InteropServices;
using System.Text.Json;

// Captures the GDI text metrics the browser host needs for Windows parity (lane D, #330).
//
// GDI reports hinted integer advance widths and cell metrics. The browser exposes only unhinted
// fractional advances, which differ from GDI at small sizes (Segoe UI 12 px: C, T, m and x are each
// one pixel narrower). The host therefore uses this Windows-captured snapshot for the faces and
// sizes WinForms uses by default, and falls back to rounded browser measurement elsewhere.
//
// Run on Windows (x86 or x64): dotnet run --project tools/GdiFontMetrics -- <output.json>
// The snapshot records the Windows build and each font file's version, so a regeneration on a
// different Windows release is visible in review.
if (args.Length != 1) throw new ArgumentException("usage: GdiFontMetrics <output.json>");

int[][] ranges = { new[] { 0x20, 0x7e }, new[] { 0xa0, 0x17f }, new[] { 0x2010, 0x2027 }, new[] { 0x2030, 0x203a },
    new[] { 0x20ac, 0x20ac }, new[] { 0x2122, 0x2122 } };
int[] heights = Enumerable.Range(8, 17).Select(h => -h).Append(-32).ToArray(); // -8 .. -24 and -32 em pixels
var styles = new (string Face, int Weight, int Italic)[]
{
    ("Segoe UI", 400, 0), ("Segoe UI", 700, 0), ("Segoe UI", 400, 1), ("Segoe UI", 700, 1),
    ("Microsoft Sans Serif", 400, 0), ("Microsoft Sans Serif", 700, 0), ("Tahoma", 400, 0), ("Tahoma", 700, 0)
};

var fonts = new List<object>();
var versions = new Dictionary<string, string>();
IntPtr dc = Native.CreateCompatibleDC(IntPtr.Zero);
foreach (var (face, weight, italic) in styles)
foreach (int height in heights)
{
    var font = Native.Create(face, height, weight, italic);
    IntPtr previous = Native.SelectObject(dc, font);
    byte[] metrics = new byte[60];
    if (Native.GetTextMetricsW(dc, metrics) == 0) throw new InvalidOperationException("GetTextMetricsW failed for " + face);
    string actual = Native.Face(dc);
    if (actual != face) throw new InvalidOperationException(face + " is not installed (GDI selected " + actual + ")");
    var widths = new List<byte>();
    foreach (int[] range in ranges)
    {
        int[] buffer = new int[range[1] - range[0] + 1];
        if (Native.GetCharWidth32W(dc, (uint)range[0], (uint)range[1], buffer) == 0) throw new InvalidOperationException("GetCharWidth32W failed");
        foreach (int width in buffer) widths.Add(checked((byte)width));
    }
    versions.TryAdd(face, Native.FontVersion(dc));
    fonts.Add(new { face, weight, italic, height, textMetric = Convert.ToBase64String(metrics), advances = Convert.ToBase64String(widths.ToArray()) });
    Native.SelectObject(dc, previous);
    Native.DeleteObject(font);
}
Native.DeleteDC(dc);
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    source = "tools/GdiFontMetrics",
    windows = Environment.OSVersion.Version.ToString(),
    fontVersions = versions,
    // TEXTMETRICW (x86 layout, 60 bytes) is stored verbatim; advances are GetCharWidth32W bytes in range order.
    ranges, fonts
}, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine("Wrote " + fonts.Count + " font metric records to " + args[0]);

static unsafe class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct LogFont
    {
        public int Height, Width, Escapement, Orientation, Weight;
        public byte Italic, Underline, StrikeOut, Charset, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FaceName;
    }

    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontIndirectW(ref LogFont font);
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] public static extern int DeleteDC(IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32")] public static extern int DeleteObject(IntPtr value);
    [DllImport("gdi32")] public static extern int GetTextMetricsW(IntPtr dc, byte[] metric);
    [DllImport("gdi32")] public static extern int GetCharWidth32W(IntPtr dc, uint first, uint last, int[] widths);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern int GetTextFaceW(IntPtr dc, int count, char[] face);
    [DllImport("gdi32")] static extern uint GetFontData(IntPtr dc, uint table, uint offset, byte[]? buffer, uint length);

    // Default character set and quality, as Font.ToLogFont produces for WinForms' default font.
    public static IntPtr Create(string face, int height, int weight, int italic)
    {
        var font = new LogFont { Height = height, Weight = weight, Italic = (byte)italic, Charset = 1, FaceName = face };
        return CreateFontIndirectW(ref font);
    }

    public static string Face(IntPtr dc)
    {
        char[] buffer = new char[64];
        int length = GetTextFaceW(dc, buffer.Length, buffer);
        return new string(buffer, 0, Math.Max(0, length - 1));
    }

    // The 'head' table's fontRevision (16.16 fixed point), which identifies the font build.
    public static string FontVersion(IntPtr dc)
    {
        const uint head = 0x64616568; // 'head' in little-endian tag order
        byte[] table = new byte[8];
        if (GetFontData(dc, head, 0, table, 8) != 8) return "unknown";
        int revision = (table[4] << 24) | (table[5] << 16) | (table[6] << 8) | table[7];
        return (revision / 65536.0).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
    }
}
