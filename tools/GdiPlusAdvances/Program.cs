using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text.Json;

// Captures the design advance widths GDI+ lays text out with (lane D of #329, decision 0205,
// Stage 525): per face of gdiplus-font-families.json and per FontStyle (regular, bold, italic,
// bold italic), each character's advance in design units, or 0xFFFF where the font has no glyph
// (GDI+ would fall back to another font there), or 0xFFFE for a character GDI+ lays out specially.
//
// The advance is what GenericTypographic MeasureString (with MeasureTrailingSpaces) reports for
// the character alone at an em size equal to the family's em height, so it is in design units.
// The tool checks, for every character and style at several em sizes and every text rendering
// hint, that GDI+ measures exactly what gdiplus-text.mjs computes from it:
//   typographic width  = float32(float32(advance x em) / emHeight)
//   default width      = w + pad + pad, w as above over round(advance x 1.03) ("tracked"), and
//                        pad = float32(em x float32(1/6)), each sum rounded to float32
// A failure throws, so a capture only exists where the model holds.
//
// Run on Windows: dotnet run -c Release --project tools/GdiPlusAdvances -- <output.json>
// The output is demos/stage-74-executable-entry/gdiplus-advances.json. Draws nothing on screen.
if (args.Length != 1) throw new ArgumentException("usage: GdiPlusAdvances <output.json>");

int[][] ranges = { new[] { 0x20, 0x7e }, new[] { 0xa0, 0x17f }, new[] { 0x2010, 0x2027 }, new[] { 0x2030, 0x203a },
    new[] { 0x20ac, 0x20ac }, new[] { 0x2122, 0x2122 } };
string[] faces = { "Segoe UI", "Microsoft Sans Serif", "Tahoma", "Arial", "Times New Roman", "Courier New" };
int[] special = { 0xad };
float[] checkSizes = { 12f, 13.333333f, 16.5f };
var hints = (TextRenderingHint[])Enum.GetValues(typeof(TextRenderingHint));

using var bitmap = new Bitmap(4, 4, PixelFormat.Format32bppRgb);
using var graphics = Graphics.FromImage(bitmap);
var typographic = (StringFormat)StringFormat.GenericTypographic.Clone();
typographic.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
var standard = new StringFormat(StringFormatFlags.MeasureTrailingSpaces);
float F(double value) => (float)value;
float pad(float em) => F(em * F(1.0 / 6));

var result = new SortedDictionary<string, object>();
foreach (string face in faces)
{
    using var family = new FontFamily(face);
    var styles = new SortedDictionary<int, string>();
    for (int style = 0; style < 4; style++)
    {
        int emHeight = family.GetEmHeight((FontStyle)style);
        using var design = new Font(family, emHeight, (FontStyle)style, GraphicsUnit.Pixel);
        var present = Native.Present(face, emHeight, style, ranges);
        var advances = new List<ushort>();
        int index = 0;
        foreach (int[] range in ranges)
            for (int code = range[0]; code <= range[1]; code++, index++)
            {
                if (!present[index]) { advances.Add(0xffff); continue; }
                // Characters GDI+ lays out specially (a lone soft hyphen measures 1/256 short of
                // the default padding): 0xFFFE, which the host reports as unsupported.
                if (Array.IndexOf(special, code) >= 0) { advances.Add(0xfffe); continue; }
                string text = ((char)code).ToString();
                graphics.TextRenderingHint = TextRenderingHint.SystemDefault;
                float measured = graphics.MeasureString(text, design, PointF.Empty, typographic).Width;
                if (measured != MathF.Round(measured) || measured < 0 || measured >= 0xffff)
                    throw new InvalidOperationException($"{face} style {style} U+{code:X4}: design advance {measured} is not whole");
                int advance = (int)measured;
                advances.Add((ushort)advance);
                int tracked = (int)Math.Round(advance * 1.03, MidpointRounding.AwayFromZero);
                foreach (float size in checkSizes)
                {
                    using var font = new Font(family, size, (FontStyle)style, GraphicsUnit.Pixel);
                    float em = font.Size;
                    float expectedTypographic = F(F(advance * (double)em) / emHeight);
                    float expectedDefault = F(F(F(F(tracked * (double)em) / emHeight) + pad(em)) + pad(em));
                    foreach (var hint in hints)
                    {
                        graphics.TextRenderingHint = hint;
                        float t = graphics.MeasureString(text, font, PointF.Empty, typographic).Width;
                        float d = graphics.MeasureString(text, font, PointF.Empty, standard).Width;
                        if (t != expectedTypographic || d != expectedDefault)
                            throw new InvalidOperationException($"{face} style {style} U+{code:X4} at {em} px, {hint}: " +
                                $"typographic {t} (model {expectedTypographic}), default {d} (model {expectedDefault})");
                    }
                }
            }
        var bytes = new byte[advances.Count * 2];
        for (int i = 0; i < advances.Count; i++) BitConverter.TryWriteBytes(bytes.AsSpan(2 * i), advances[i]);
        styles[style] = Convert.ToBase64String(bytes);
    }
    result[face] = styles;
}
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    source = "tools/GdiPlusAdvances (decision 0205)",
    windows = Environment.OSVersion.Version.ToString(),
    format = "per face and FontStyle: base64 uint16 little-endian design advances, one per code point of ranges in order; 0xFFFF = no glyph, 0xFFFE = laid out specially (soft hyphen)",
    ranges,
    faces = result
}, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine("Wrote " + args[0]);

static unsafe class Native
{
    [DllImport("gdi32", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, int italic, int underline,
        int strikeOut, int charSet, int outPrecision, int clipPrecision, int quality, int pitchAndFamily, string face);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern int DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr gdiObject);
    [DllImport("gdi32")] static extern int DeleteObject(IntPtr gdiObject);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern int GetTextFaceW(IntPtr dc, int count, char* face);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern int GetGlyphIndicesW(IntPtr dc, string text, int count, ushort* indices, int flags);

    // Whether the face itself has a glyph for each code point (GGI_MARK_NONEXISTING_GLYPHS).
    public static bool[] Present(string face, int emHeight, int style, int[][] ranges)
    {
        var text = new System.Text.StringBuilder();
        foreach (int[] range in ranges) for (int code = range[0]; code <= range[1]; code++) text.Append((char)code);
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        IntPtr font = CreateFontW(-emHeight, 0, 0, 0, (style & 1) != 0 ? 700 : 400, (style & 2) != 0 ? 1 : 0, 0, 0, 1, 0, 0, 0, 0, face);
        IntPtr previous = SelectObject(dc, font);
        char* name = stackalloc char[64];
        GetTextFaceW(dc, 64, name);
        if (new string(name) != face) throw new InvalidOperationException(face + " is not installed");
        var present = new bool[text.Length];
        ushort* indices = stackalloc ushort[text.Length];
        if (GetGlyphIndicesW(dc, text.ToString(), text.Length, indices, 1) != text.Length) throw new InvalidOperationException("GetGlyphIndicesW failed");
        for (int i = 0; i < text.Length; i++) present[i] = indices[i] != 0xffff;
        SelectObject(dc, previous);
        DeleteObject(font);
        DeleteDC(dc);
        return present;
    }
}
