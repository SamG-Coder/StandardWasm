using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

// Captures how GDI+ draws grid-fitted text, so the browser host can draw it bit-exactly (lane D of
// #329, decision 0230, Stages 526 and 527). It samples GDI+'s ClearType blend table (every grey
// text/destination pair at each of the 7 levels). For each face, style and integer em size it records:
//   * the hinted advance of every character: GDI's NONANTIALIASED_QUALITY width at that em size,
//     which is what GDI+ places grid-fitted glyphs with;
//   * every glyph's SingleBitPerPixelGridFit ink, drawn alone by GDI+ (GDI+'s own glyphs: for
//     Tahoma and Microsoft Sans Serif they are not GDI's mono glyphs);
//   * the CLEARTYPE_NATURAL_QUALITY advances and every glyph's ClearTypeGridFit levels (0..6 per
//     colour channel), drawn alone by GDI+ through an HDC-backed Graphics, as WinForms paints.
// ClearType strings are checked in colour too, and SystemDefault (font smoothing set to ClearType,
// SystemDefault first in the process) must draw exactly as ClearTypeGridFit.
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

// GDI+ decides what SystemDefault means at the process's first text drawing: ClearType (with font
// smoothing set to ClearType) when that drawing used SystemDefault, else mono for the rest of the
// process. Draw SystemDefault first, as WinForms does, so the checks below see ClearType.
using (var first = new Font("Segoe UI", 12, FontStyle.Regular, GraphicsUnit.Pixel))
    HdcCanvas.Draw(first, "OK", 10, 10, true, TextRenderingHint.SystemDefault, 0, 0xffffff);
var clearTypeBlend = HdcCanvas.SampleClearTypeBlend();
Console.WriteLine("ClearType blend table sampled and checked");
var fonts = new List<object>();
var excluded = new List<object>();
int checkedStrings = 0, declined = 0;
string only = Environment.GetEnvironmentVariable("GLYPHS_ONLY");   // "face/style/em" while investigating
foreach (var (face, style) in styles)
foreach (int em in ems)
{
    if (only != null && only != face + "/" + style + "/" + em) continue;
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
    float cellAscent = new FontFamily(face).GetCellAscent((FontStyle)style), emHeight = new FontFamily(face).GetEmHeight((FontStyle)style);
    string MonoCheck(bool spaces)
    {
    string failure = null;
    foreach (bool typographic in new[] { true, false })
        foreach (string text in Strings.For(face, em, style))
            foreach (var (x, y) in new[] { (10f, 10f), (10.4f, 10.25f), (10.6f, 10.5f), (11.5f, 9.75f) })
            {
                var positions = Placement.Fit(text, hinted, design, codes, em, emHeight, typographic, spaces);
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
    return failure;
    }
    // The full rule (excess spread over spaces) first; a record where it fails keeps the basic rule,
    // which declines lines with spaces and an excess of 2 or more.
    bool monoSpaces = true;
    string failure = MonoCheck(true);
    if (failure != null && MonoCheck(false) == null) { Console.WriteLine($"{face} style {style} {em} px: mono keeps the basic rule ({failure})"); failure = null; monoSpaces = false; }
    // ClearTypeGridFit through an HDC-backed Graphics (as WinForms paints): GDI+'s own ClearType
    // levels, placed with CLEARTYPE_NATURAL_QUALITY widths and blended through GDI+'s table.
    var natural = Gdi.Widths(face, em, style, codes, 6);
    var clearGlyphs = new Dictionary<int, ClearGlyph>();
    var clearStream = new MemoryStream();
    foreach (int code in codes)
    {
        var glyph = HdcCanvas.LoneClearType(font, (char)code);
        clearGlyphs[code] = glyph;
        clearStream.WriteByte((byte)(sbyte)glyph.Left); clearStream.WriteByte((byte)(sbyte)glyph.Top);
        clearStream.WriteByte((byte)glyph.Width); clearStream.WriteByte((byte)glyph.Height);
        clearStream.Write(glyph.Levels);
    }
    string ClearCheck(bool spaces)
    {
    string clearFailure = null;
    foreach (bool typographic in new[] { true, false })
        foreach (string text in Strings.For(face, em, style))
            foreach (var (x, y, fg, bg) in new[] { (10f, 10f, 0x000000, 0xffffff), (10.4f, 10.25f, 0x2050a0, 0xf0e0c0), (10.6f, 10.5f, 0xffffff, 0x406080), (11.5f, 9.75f, 0x000000, 0xffffff) })
            {
                if (clearFailure != null) break;
                var positions = Placement.Fit(text, natural, design, codes, em, emHeight, typographic, spaces);
                if (positions == null) { declined++; continue; }
                var expected = HdcCanvas.ComposeClearType(text, clearGlyphs, positions, x, y, em, typographic, fg, bg, clearTypeBlend);
                var actual = HdcCanvas.Draw(font, text, x, y, typographic, TextRenderingHint.ClearTypeGridFit, fg, bg);
                if (!expected.SequenceEqual(actual))
                {
                    int first = Enumerable.Range(0, actual.Length).First(i => actual[i] != expected[i]);
                    int count = Enumerable.Range(0, actual.Length).Count(i => actual[i] != expected[i]);
                    clearFailure = $"{(typographic ? "typographic" : "default")} at ({x}, {y}), {fg:x6} on {bg:x6}: \"{text}\" differs from the ClearType model " +
                        $"({count} pixels, first ({first % 400}, {first / 400}) expected {expected[first]:x6} got {actual[first]:x6})";
                    if (only != null)
                        for (int row = first / 400 - 1; row <= first / 400 + 3; row++)
                            Console.WriteLine($"row {row}: actual " + string.Join(" ", Enumerable.Range(8, 22).Select(c => actual[row * 400 + c].ToString("x6"))) + " | expect " + string.Join(" ", Enumerable.Range(8, 22).Select(c => expected[row * 400 + c].ToString("x6"))));
                }
                else checkedStrings++;
                // SystemDefault, with font smoothing set to ClearType, draws exactly as ClearTypeGridFit.
                if (fg == 0x2050a0)
                {
                    var system = HdcCanvas.Draw(font, text, x, y, typographic, TextRenderingHint.SystemDefault, fg, bg);
                    int differing = Enumerable.Range(0, actual.Length).Count(i => actual[i] != system[i]);
                    if (differing > 0) clearFailure ??= $"SystemDefault differs from ClearTypeGridFit for \"{text}\" in {differing} pixels";
                }
            }
    return clearFailure;
    }
    bool clearSpaces = true;
    string clearFailure = ClearCheck(true);
    if (clearFailure != null && ClearCheck(false) == null) { Console.WriteLine($"{face} style {style} {em} px: ClearType keeps the basic rule ({clearFailure})"); clearFailure = null; clearSpaces = false; }
    if (failure != null)
    {
        // The model does not hold for this record: leave it out, so the host reports a named error.
        excluded.Add(new { face, style, em, mode = "mono", failure });
        Console.WriteLine($"{face} style {style} {em} px: mono excluded, {failure}");
    }
    if (clearFailure != null)
    {
        excluded.Add(new { face, style, em, mode = "clearType", failure = clearFailure });
        Console.WriteLine($"{face} style {style} {em} px: ClearType excluded, {clearFailure}");
    }
    string Deflate(MemoryStream raw)
    {
        var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.SmallestSize, true)) raw.WriteTo(deflate);
        return Convert.ToBase64String(compressed.ToArray());
    }
    fonts.Add(new
    {
        face, style, em,
        hinted = failure == null ? Convert.ToBase64String(hinted.Select(w => (byte)w).ToArray()) : null,
        mono = failure == null ? Deflate(stream) : null,
        monoSpaces = failure == null ? monoSpaces : (bool?)null,
        natural = clearFailure == null ? Convert.ToBase64String(natural.Select(w => (byte)w).ToArray()) : null,
        clearTypeSpaces = clearFailure == null ? clearSpaces : (bool?)null,
        clearType = clearFailure == null ? Deflate(clearStream) : null
    });
    Console.WriteLine($"{face} style {style} {em} px: {checkedStrings} strings checked so far, {declined} declined");
}
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    source = "tools/GdiPlusGlyphs (decision 0230)",
    windows = Environment.OSVersion.Version.ToString(),
    ranges,
    glyphFormat = "deflate-raw; per glyph: int8 left, int8 top (from the drawing origin, after rounding), uint8 width, uint8 height, ink[height][width] (0 or 1)",
    hintedFormat = "base64 uint8 per code point: GDI NONANTIALIASED_QUALITY advance at the em size",
    naturalFormat = "base64 uint8 per code point: GDI CLEARTYPE_NATURAL_QUALITY advance at the em size",
    clearTypeFormat = "deflate-raw; per glyph: int8 left, int8 top, uint8 width, uint8 height, levels[height][width][3] (red, green, blue, 0..6)",
    clearTypeBlend = clearTypeBlend.Encode(),
    clearTypeBlendFormat = "deflate-raw; output for level 0..6 (0: a zero channel of a touched pixel), text 0..255, destination 0..255, delta-coded along the destination",
    checkedStrings,
    excluded,
    fonts
}) + "\n");
Console.WriteLine("Wrote " + args[0]);

record Glyph(int Left, int Top, int Width, int Height, bool[] Ink);
record ClearGlyph(int Left, int Top, int Width, int Height, byte[] Levels);

static class Strings
{
    // Fixed strings plus random ones per font record (seeded, so the capture is reproducible).
    public static IEnumerable<string> For(string face, int em, int style)
    {
        string[] fixedStrings = { "Hello, World!", "OK", "Cancel", "File", "Edit", "View", "Help", "button1", "label1", "Form1",
            "iiiiiiiiiiiiiiiiiiii", "mmmmmmmmmm", "WWWW", "The quick brown fox", "a b c d e f",
            "a b c d e f g h", "i i i i i i i i i i i i", "ii ii ii ii ii ii ii ii", "l l l l l l l", "Hellooooooo World", "OK Cancel Apply Help", "\u00c0\u00e9\u00f1\u00fc\u00df\u20ac\u2122" };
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
    // spaces: whether excess may be spread over spaces (the full rule). Without it, as for records
    // where the full rule did not hold, lines needing that are declined.
    public static int[] Fit(string text, int[] hinted, int[] design, int[] codes, int em, float emHeight, bool typographic, bool spaces = true)
    {
        int n = text.Length;
        var advance = new int[n];
        var idealOf = new double[n];
        double ideal = 0;
        for (int i = 0; i < n; i++)
        {
            int index = Array.IndexOf(codes, (int)text[i]);
            if (index < 0 || design[index] >= 0xfffe) return null;
            advance[i] = hinted[index];
            int units = typographic ? design[index] : (int)Math.Round(design[index] * 1.03, MidpointRounding.AwayFromZero);
            idealOf[i] = units * (double)em / emHeight;
            ideal += idealOf[i];
        }
        int target = ((int)Math.Floor(16 * ideal) + 7) >> 4;
        int excess = advance.Sum() - target;
        var spaceIndices = Enumerable.Range(0, n - 1).Where(i => text[i] == ' ').ToArray();
        if (-excess >= 12) return null;                                       // GDI+ may widen the line
        if (excess >= 2 && !typographic) return null;                          // the default format's rule is not modelled
        if (excess >= 2 && spaceIndices.Length > 0 && !spaces) return null;
        var cut = new HashSet<int>();
        if (excess > 0)
        {
            advance[n - 1]--; excess--;
            if (excess > 0 && spaceIndices.Length > 0)
            {
                // Spaces first: each may give up its hinted width less half its ideal width
                // (rounded up); the cuts spread evenly by a float32 step k/m over an accumulator
                // that starts at 0.5 and cuts each time it exceeds 1.
                int m = spaceIndices.Length, first = spaceIndices[0];
                int cap = advance[first] - (int)Math.Ceiling(idealOf[first] / 2);
                int k = Math.Min(excess, Math.Max(0, cap) * m);
                double accumulator = 0.5, step = (float)((double)k / m);
                foreach (int i in spaceIndices)
                {
                    accumulator += step;
                    while (accumulator > 1) { accumulator -= 1; advance[i]--; excess--; cut.Add(i); }
                }
            }
            // Then from the end, skipping spaces and a glyph whose following space was cut.
            for (int i = n - 2; excess > 0 && i >= 0; i--)
            {
                if (text[i] == ' ' || (text[i + 1] == ' ' && cut.Contains(i + 1))) continue;
                advance[i]--; excess--;
            }
            if (excess > 0) return null;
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

    // ClearType widths need a DC that can show ClearType: on a new memory DC (a 1-bpp bitmap) GDI
    // reports CLEARTYPE_NATURAL_QUALITY widths without ClearType. Those use the 32-bpp DIB DC.
    public static int[] Widths(string face, int em, int style, int[] codes, int quality = 3)
    {
        IntPtr dc = quality == 3 ? CreateCompatibleDC(IntPtr.Zero) : HdcCanvas.Dc;
        IntPtr font = CreateFontW(-em, 0, 0, 0, (style & 1) != 0 ? 700 : 400, (style & 2) != 0 ? 1 : 0, 0, 0, 1, 0, 0, quality, 0, face);
        IntPtr previous = SelectObject(dc, font);
        var widths = new int[codes.Length];
        for (int i = 0; i < codes.Length; i++) { int w; GetCharWidth32W(dc, codes[i], codes[i], &w); widths[i] = w; }
        SelectObject(dc, previous);
        DeleteObject(font);
        if (quality == 3) DeleteDC(dc);
        return widths;
    }
}

// GDI+ drawing through an HDC-backed Graphics on a 32-bpp DIB section, as WinForms paints.
static unsafe class HdcCanvas
{
    const int Width = 400, Height = 64;
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, int* info, int usage, out IntPtr bits, IntPtr section, int offset);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr gdiObject);
    [DllImport("gdi32")] static extern int GdiFlush();
    static readonly IntPtr dc;
    static readonly int* pixels;
    public static IntPtr Dc => dc;
    // Black-on-white channel values of ClearType levels 0..6 (GDI+ on Windows 11).
    static readonly int[] levelValues = { 255, 224, 191, 156, 116, 72, 0 };

    static HdcCanvas()
    {
        dc = CreateCompatibleDC(IntPtr.Zero);
        int* info = stackalloc int[10];
        for (int i = 0; i < 10; i++) info[i] = 0;
        info[0] = 40; info[1] = Width; info[2] = -Height; info[3] = 1 | (32 << 16);
        SelectObject(dc, CreateDIBSection(dc, info, 0, out IntPtr bits, IntPtr.Zero, 0));
        pixels = (int*)bits;
    }

    public static int[] Draw(Font font, string text, float x, float y, bool typographic, TextRenderingHint hint, int fg, int bg)
    {
        GdiFlush();
        for (int i = 0; i < Width * Height; i++) pixels[i] = bg;
        using (var graphics = Graphics.FromHdc(dc))
        using (var brush = new SolidBrush(Color.FromArgb(255, (fg >> 16) & 255, (fg >> 8) & 255, fg & 255)))
        {
            graphics.TextRenderingHint = hint;
            graphics.DrawString(text, font, brush, x, y, typographic ? StringFormat.GenericTypographic : StringFormat.GenericDefault);
        }
        GdiFlush();
        var result = new int[Width * Height];
        for (int i = 0; i < result.Length; i++) result[i] = pixels[i] & 0xffffff;
        return result;
    }

    static int LevelOf(int value)
    {
        int level = Array.IndexOf(levelValues, value);
        if (level < 0) throw new InvalidOperationException("ClearType channel value " + value + " is not a black-on-white level");
        return level;
    }

    // A lone glyph's ClearType levels, relative to the drawing origin (40, 20).
    public static ClearGlyph LoneClearType(Font font, char c)
    {
        var drawn = Draw(font, c.ToString(), 40, 20, true, TextRenderingHint.ClearTypeGridFit, 0, 0xffffff);
        int left = Width, top = Height, right = -1, bottom = -1;
        for (int i = 0; i < drawn.Length; i++)
            if (drawn[i] != 0xffffff) { int px = i % Width, py = i / Width; left = Math.Min(left, px); right = Math.Max(right, px); top = Math.Min(top, py); bottom = Math.Max(bottom, py); }
        if (right < 0) return new ClearGlyph(0, 0, 0, 0, Array.Empty<byte>());
        if (left == 0 || top == 0 || right == Width - 1 || bottom == Height - 1) throw new InvalidOperationException("glyph U+" + ((int)c).ToString("X4") + " touches the canvas edge");
        int w = right - left + 1, h = bottom - top + 1;
        var levels = new byte[w * h * 3];
        for (int py = top; py <= bottom; py++)
            for (int px = left; px <= right; px++)
            {
                int value = drawn[py * Width + px], at = ((py - top) * w + px - left) * 3;
                if (value == 0xffffff) continue;
                for (int channel = 0; channel < 3; channel++) levels[at + channel] = (byte)LevelOf((value >> (16 - 8 * channel)) & 0xff);
            }
        return new ClearGlyph(left - 40, top - 20, w, h, levels);
    }

    // The model's picture: levels add per channel (capped at 6); a pixel with no level stays the
    // destination, all three at 6 is the exact text colour, anything else blends per channel.
    public static int[] ComposeClearType(string text, Dictionary<int, ClearGlyph> glyphs, int[] pen, float x, float y, int em, bool typographic, int fg, int bg, ClearTypeBlend blend)
    {
        float left = typographic ? x : (float)(x + (float)(em * (1.0f / 6)));
        int originX = (int)Math.Floor(left + 0.5), originY = (int)Math.Floor(y + 0.5);
        var levels = new int[Width * Height * 3];
        var touched = new bool[Width * Height];
        for (int i = 0; i < text.Length; i++)
        {
            var glyph = glyphs[text[i]];
            for (int gy = 0; gy < glyph.Height; gy++)
                for (int gx = 0; gx < glyph.Width; gx++)
                {
                    int at = (gy * glyph.Width + gx) * 3;
                    if (glyph.Levels[at] == 0 && glyph.Levels[at + 1] == 0 && glyph.Levels[at + 2] == 0) continue;
                    int px = originX + pen[i] + glyph.Left + gx, py = originY + glyph.Top + gy;
                    if (px < 0 || px >= Width || py < 0 || py >= Height) continue;
                    int p = py * Width + px;
                    touched[p] = true;
                    for (int channel = 0; channel < 3; channel++) levels[p * 3 + channel] = Math.Min(6, levels[p * 3 + channel] + glyph.Levels[at + channel]);
                }
        }
        var result = new int[Width * Height];
        for (int p = 0; p < result.Length; p++)
        {
            if (!touched[p]) { result[p] = bg; continue; }
            if (levels[p * 3] == 6 && levels[p * 3 + 1] == 6 && levels[p * 3 + 2] == 6) { result[p] = fg; continue; }
            int color = 0;
            for (int channel = 0; channel < 3; channel++)
            {
                int shift = 16 - 8 * channel;
                color |= blend.Output(levels[p * 3 + channel], (fg >> shift) & 0xff, (bg >> shift) & 0xff) << shift;
            }
            result[p] = color;
        }
        return result;
    }

    // GDI+'s ClearType blend: for each grey text/destination pair, one channel per level, read from
    // pixels of a reference string that carry that level in a touched (not all-6) pixel.
    public static ClearTypeBlend SampleClearTypeBlend()
    {
        using var font = new Font("Segoe UI", 16, FontStyle.Regular, GraphicsUnit.Pixel);
        const string text = "Hello, Wg!fiAVry@MW%&";
        var reference = Draw(font, text, 2, 2, true, TextRenderingHint.ClearTypeGridFit, 0, 0xffffff);
        var position = new (int Pixel, int Shift)[7];
        for (int i = 0; i < 7; i++) position[i] = (-1, 0);
        for (int i = 0; i < reference.Length; i++)
        {
            if (reference[i] == 0xffffff || reference[i] == 0) continue;
            for (int shift = 16; shift >= 0; shift -= 8)
            {
                int level = LevelOf((reference[i] >> shift) & 0xff);
                if (position[level].Pixel < 0) position[level] = (i, shift);
            }
        }
        if (position.Any(p => p.Pixel < 0)) throw new InvalidOperationException("The ClearType reference string does not show every level");
        var blend = new ClearTypeBlend();
        for (int fg = 0; fg < 256; fg++)
            for (int bg = 0; bg < 256; bg++)
            {
                var drawn = Draw(font, text, 2, 2, true, TextRenderingHint.ClearTypeGridFit, fg * 0x010101, bg * 0x010101);
                for (int level = 0; level < 7; level++) blend.Set(level, fg, bg, (drawn[position[level].Pixel] >> position[level].Shift) & 0xff);
            }
        return blend;
    }
}

sealed class ClearTypeBlend
{
    readonly byte[] table = new byte[7 * 256 * 256];
    public int Output(int level, int text, int destination) => table[(level * 256 + text) * 256 + destination];
    public void Set(int level, int text, int destination, int value) => table[(level * 256 + text) * 256 + destination] = (byte)value;
    public string Encode()
    {
        var coded = new byte[table.Length];
        for (int row = 0; row < table.Length; row += 256)
        {
            coded[row] = table[row];
            for (int i = row + 1; i < row + 256; i++) coded[i] = (byte)(table[i] - table[i - 1]);
        }
        var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.SmallestSize, true)) deflate.Write(coded);
        return Convert.ToBase64String(compressed.ToArray());
    }
}
