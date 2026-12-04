using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

// Captures how GDI+ draws grid-fitted text, so the browser host can draw it bit-exactly (lane D of
// #329, decision 0230, Stage 526). For each face, style and integer em size it records:
//   * the hinted advance of every character: GDI's NONANTIALIASED_QUALITY width at that em size,
//     which is what GDI+ places grid-fitted glyphs with;
//   * every glyph's SingleBitPerPixelGridFit ink, drawn alone by GDI+ (GDI+'s own glyphs: for
//     Tahoma and Microsoft Sans Serif they are not GDI's mono glyphs).
// It then checks the placement model gdiplus-text.mjs uses (decision 0230) on whole strings: test
// strings drawn by GDI+ at several origins, in GenericTypographic and the default format, must
// equal the captured glyphs composed at the model's positions, except where the model declines
// (the host reports those as named errors). A font record with any mismatch is left out and listed
// under "excluded", so the capture exists only where the model held for every test string.
//
// Run on Windows (x86, as the oracle):
//   dotnet build -c Release tools/GdiPlusGlyphs
//   "C:/Program Files (x86)/dotnet/dotnet.exe" tools/GdiPlusGlyphs/bin/Release/net10.0-windows/GdiPlusGlyphs.dll <output.json>
// The output is demos/stage-74-executable-entry/gdiplus-glyphs.json. Draws only into bitmaps.
if (args.Length != 1) throw new ArgumentException("usage: GdiPlusGlyphs <output.json>");

int[][] ranges = { new[] { 0x20, 0x7e }, new[] { 0xa0, 0xff }, new[] { 0x2013, 0x2014 }, new[] { 0x2018, 0x2019 },
    new[] { 0x201c, 0x201d }, new[] { 0x2022, 0x2022 }, new[] { 0x2026, 0x2026 }, new[] { 0x20ac, 0x20ac }, new[] { 0x2122, 0x2122 } };
var codes = ranges.SelectMany(r => Enumerable.Range(r[0], r[1] - r[0] + 1)).ToArray();
int[] ems = { 11, 12, 13, 16, 18 };
// Microsoft Sans Serif has no bold font: GDI+ emboldens it synthetically, and its bold glyphs then
// do not sit at GDI's bold advances ("WWWW" at 11 px), so that style is left out (a named error).
var styles = new (string Face, int Style)[] { ("Segoe UI", 0), ("Segoe UI", 1), ("Segoe UI", 2), ("Microsoft Sans Serif", 0), ("Tahoma", 0), ("Tahoma", 1) };
var advancesSnapshot = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../../../demos/stage-74-executable-entry/gdiplus-advances.json")));

var fonts = new List<object>();
var excluded = new List<object>();
int checkedStrings = 0, declined = 0;
foreach (var (face, style) in styles)
foreach (int em in ems)
{
    using var font = new Font(face, em, (FontStyle)style, GraphicsUnit.Pixel);
    var hinted = Gdi.Widths(face, em, style, codes);
    var glyphs = new Dictionary<int, Glyph>();
    var stream = new MemoryStream();
    foreach (int code in codes)
    {
        var glyph = Canvas.Lone(font, (char)code);
        glyphs[code] = glyph;
        stream.WriteByte((byte)(sbyte)glyph.Left); stream.WriteByte((byte)(sbyte)glyph.Top);
        stream.WriteByte((byte)glyph.Width); stream.WriteByte((byte)glyph.Height);
        foreach (bool ink in glyph.Ink) stream.WriteByte(ink ? (byte)1 : (byte)0);
    }
    // Design advances (decision 0205) for the ideal line width.
    var design = Design.Of(advancesSnapshot, face, style, codes);
    string failure = null;
    float cellAscent = new FontFamily(face).GetCellAscent((FontStyle)style), emHeight = new FontFamily(face).GetEmHeight((FontStyle)style);
    foreach (bool typographic in new[] { true, false })
        foreach (string text in Strings.For(face, em, style))
            foreach (var (x, y) in new[] { (10f, 10f), (10.4f, 10.25f), (10.6f, 10.5f), (11.5f, 9.75f) })
            {
                var positions = Placement.Fit(text, hinted, design, codes, em, emHeight, typographic);
                if (positions == null) { declined++; continue; }
                if (failure != null) continue;
                var expected = Canvas.Compose(text, glyphs, positions, x, y, em, typographic, cellAscent, emHeight);
                var actual = Canvas.Draw(font, text, x, y, typographic);
                if (!expected.SequenceEqual(actual))
                {
                    string found = "none";
                    for (int sy = -2; sy <= 2; sy++) for (int sx = -2; sx <= 2; sx++)
                    {
                        bool same = true;
                        for (int i = 0; i < actual.Length && same; i++) { int px = i % 400 - sx, py = i / 400 - sy; bool e = px >= 0 && px < 400 && py >= 0 && py < 64 && expected[py * 400 + px]; if (e != actual[i]) same = false; }
                        if (same) found = $"({sx}, {sy})";
                    }
                    failure ??= $"{(typographic ? "typographic" : "default")} at ({x}, {y}): \"{text}\" differs from the model (shift {found})";
                }
                else checkedStrings++;
            }
    if (failure != null)
    {
        // The model does not hold for this record: leave it out, so the host reports a named error.
        excluded.Add(new { face, style, em, failure });
        Console.WriteLine($"{face} style {style} {em} px: excluded, {failure}");
        continue;
    }
    var compressed = new MemoryStream();
    using (var deflate = new DeflateStream(compressed, CompressionLevel.SmallestSize, true)) stream.WriteTo(deflate);
    fonts.Add(new { face, style, em, hinted = Convert.ToBase64String(hinted.Select(w => (byte)w).ToArray()), mono = Convert.ToBase64String(compressed.ToArray()) });
    Console.WriteLine($"{face} style {style} {em} px: {checkedStrings} strings checked so far, {declined} declined");
}
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    source = "tools/GdiPlusGlyphs (decision 0230)",
    windows = Environment.OSVersion.Version.ToString(),
    ranges,
    glyphFormat = "deflate-raw; per glyph: int8 left, int8 top (from the drawing origin, after rounding), uint8 width, uint8 height, ink[height][width] (0 or 1)",
    hintedFormat = "base64 uint8 per code point: GDI NONANTIALIASED_QUALITY advance at the em size",
    checkedStrings,
    excluded,
    fonts
}) + "\n");
Console.WriteLine("Wrote " + args[0]);

record Glyph(int Left, int Top, int Width, int Height, bool[] Ink);

static class Strings
{
    // Fixed strings plus random ones per font record (seeded, so the capture is reproducible).
    public static IEnumerable<string> For(string face, int em, int style)
    {
        string[] fixedStrings = { "Hello, World!", "OK", "Cancel", "File", "Edit", "View", "Help", "button1", "label1", "Form1",
            "iiiiiiiiiiiiiiiiiiii", "mmmmmmmmmm", "WWWW", "The quick brown fox", "a b c d e f", "\u00c0\u00e9\u00f1\u00fc\u00df\u20ac\u2122" };
        foreach (string text in fixedStrings) yield return text;
        var random = new Random(em * 31 + style * 7 + face.Length);
        const string alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .,:;!?()-'\"";
        for (int i = 0; i < 40; i++)
        {
            int length = random.Next(2, 28);
            var chars = new char[length];
            for (int j = 0; j < length; j++) chars[j] = alphabet[random.Next(alphabet.Length)];
            string text = new string(chars).Trim();
            if (text.Length > 0) yield return text;
        }
    }
}

static class Design
{
    public static int[] Of(JsonDocument snapshot, string face, int style, int[] codes)
    {
        var root = snapshot.RootElement;
        var map = new Dictionary<int, int>();
        int index = 0;
        foreach (var range in root.GetProperty("ranges").EnumerateArray())
            for (int code = range[0].GetInt32(); code <= range[1].GetInt32(); code++) map[code] = index++;
        var bytes = Convert.FromBase64String(root.GetProperty("faces").GetProperty(face).GetProperty(style.ToString()).GetString());
        return codes.Select(code => map.TryGetValue(code, out int i) ? BitConverter.ToUInt16(bytes, 2 * i) : 0xffff).Select(v => (int)v).ToArray();
    }
}

// Decision 0230's grid-fit placement: pen advances relative to the first glyph, or null where the
// model declines.
static class Placement
{
    public static int[] Fit(string text, int[] hinted, int[] design, int[] codes, int em, float emHeight, bool typographic)
    {
        int n = text.Length;
        var advance = new int[n];
        double ideal = 0;
        for (int i = 0; i < n; i++)
        {
            int index = Array.IndexOf(codes, (int)text[i]);
            if (index < 0 || design[index] >= 0xfffe) return null;
            advance[i] = hinted[index];
            int units = typographic ? design[index] : (int)Math.Round(design[index] * 1.03, MidpointRounding.AwayFromZero);
            ideal += units * (double)em / emHeight;
        }
        int target = ((int)Math.Floor(16 * ideal) + 7) >> 4;
        int excess = advance.Sum() - target;
        int spaces = text.Take(n - 1).Count(c => c == ' ');
        if (-excess >= 12) return null;                         // GDI+ may widen the line
        if (excess >= 2 && (spaces > 0 || !typographic)) return null;
        if (excess > 0)
        {
            advance[n - 1]--; excess--;
            for (int i = n - 2; excess > 0 && i >= 0; i--) { if (text[i] == ' ') continue; advance[i]--; excess--; }
        }
        var pen = new int[n];
        for (int i = 1; i < n; i++) pen[i] = pen[i - 1] + advance[i - 1];
        return pen;
    }
}

static unsafe class Canvas
{
    const int Width = 400, Height = 64;
    static readonly Bitmap bitmap = new(Width, Height, PixelFormat.Format32bppRgb);
    static readonly Graphics graphics = Graphics.FromImage(bitmap);

    public static bool[] Draw(Font font, string text, float x, float y, bool typographic)
    {
        graphics.Clear(Color.White);
        graphics.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        graphics.DrawString(text, font, Brushes.Black, x, y, typographic ? StringFormat.GenericTypographic : StringFormat.GenericDefault);
        graphics.Flush();
        var data = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var ink = new bool[Width * Height];
        for (int row = 0; row < Height; row++)
        {
            int* line = (int*)((byte*)data.Scan0 + row * data.Stride);
            for (int column = 0; column < Width; column++)
            {
                int pixel = line[column] & 0xffffff;
                if (pixel != 0 && pixel != 0xffffff) throw new InvalidOperationException("SingleBitPerPixelGridFit drew a partial pixel");
                ink[row * Width + column] = pixel == 0;
            }
        }
        bitmap.UnlockBits(data);
        return ink;
    }

    // A lone glyph's ink, relative to the drawing origin (40, 20) of a typographic draw.
    public static Glyph Lone(Font font, char c)
    {
        var ink = Draw(font, c.ToString(), 40, 20, true);
        int left = Width, top = Height, right = -1, bottom = -1;
        for (int i = 0; i < ink.Length; i++)
            if (ink[i]) { int x = i % Width, y = i / Width; left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
        if (right < 0) return new Glyph(0, 0, 0, 0, Array.Empty<bool>());
        if (left == 0 || top == 0 || right == Width - 1 || bottom == Height - 1) throw new InvalidOperationException("glyph U+" + ((int)c).ToString("X4") + " touches the canvas edge");
        var mask = new bool[(right - left + 1) * (bottom - top + 1)];
        for (int y = top; y <= bottom; y++) for (int x = left; x <= right; x++) mask[(y - top) * (right - left + 1) + x - left] = ink[y * Width + x];
        return new Glyph(left - 40, top - 20, right - left + 1, bottom - top + 1, mask);
    }

    // The model's picture: the origin rounds half up in x (the default format adds em/6 first) and
    // in y, and moves the glyphs from their capture at (40, 20).
    public static bool[] Compose(string text, Dictionary<int, Glyph> glyphs, int[] pen, float x, float y, int em, bool typographic, float cellAscent, float emHeight)
    {
        float ascent = (float)(cellAscent * em / emHeight);
        float left = typographic ? x : (float)(x + (float)(em * (1.0f / 6)));
        int originX = (int)Math.Floor(left + 0.5);
        int shiftY = (int)Math.Floor(y + 0.5) - 20;
        var ink = new bool[Width * Height];
        for (int i = 0; i < text.Length; i++)
        {
            var glyph = glyphs[text[i]];
            for (int gy = 0; gy < glyph.Height; gy++)
                for (int gx = 0; gx < glyph.Width; gx++)
                {
                    if (!glyph.Ink[gy * glyph.Width + gx]) continue;
                    int px = originX + pen[i] + glyph.Left + gx, py = 20 + shiftY + glyph.Top + gy;
                    if (px >= 0 && px < Width && py >= 0 && py < Height) ink[py * Width + px] = true;
                }
        }
        return ink;
    }
}

static unsafe class Gdi
{
    [DllImport("gdi32", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, int italic, int underline,
        int strikeOut, int charSet, int outPrecision, int clipPrecision, int quality, int pitchAndFamily, string face);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern int DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr gdiObject);
    [DllImport("gdi32")] static extern int DeleteObject(IntPtr gdiObject);
    [DllImport("gdi32")] static extern int GetCharWidth32W(IntPtr dc, int first, int last, int* widths);

    public static int[] Widths(string face, int em, int style, int[] codes)
    {
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        IntPtr font = CreateFontW(-em, 0, 0, 0, (style & 1) != 0 ? 700 : 400, (style & 2) != 0 ? 1 : 0, 0, 0, 1, 0, 0, 3, 0, face);
        IntPtr previous = SelectObject(dc, font);
        var widths = new int[codes.Length];
        for (int i = 0; i < codes.Length; i++) { int w; GetCharWidth32W(dc, codes[i], codes[i], &w); widths[i] = w; }
        SelectObject(dc, previous);
        DeleteObject(font);
        DeleteDC(dc);
        return widths;
    }
}
