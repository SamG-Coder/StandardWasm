using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

// Captures how Windows GDI rasterizes text, so the browser host can draw it bit-exactly (lane D,
// issue #329, decision 0117).
//
// GDI text output is a per-pixel blend of the text colour over the destination, weighted by a
// coverage level. The probes behind decision 0117 established, on this Windows build:
//   * Every quality mode positions glyphs at integer pixels, with GDI's hinted advances, and a
//     glyph's coverage does not depend on its x position.
//   * NONANTIALIASED_QUALITY: coverage is 0 or 1 and the output is the text colour or untouched.
//   * ANTIALIASED_QUALITY: one coverage level 0..16 per pixel. The output channel depends only on
//     the level and (text - destination) for that channel.
//   * ClearType, which DEFAULT_QUALITY means while font smoothing is ClearType: one level 0..6 per
//     colour channel. The output channel depends on the level, the text channel and the
//     destination channel, through a gamma table (FontSmoothingGamma, 1.2 by default). It is not
//     a function of their difference, and even level 6 is quantized (text 64 over 0 gives 65), so
//     the full table is captured.
//   * Overlapping glyphs (kerning pairs, italic overhang) add their levels, clamped to the maximum.
// The tool therefore records, per font and quality mode, each glyph's coverage levels (inverted
// from a black-on-white TextOutW of that glyph alone), plus the blend tables for the two
// antialiased modes. Every invariant above is checked while capturing; a failure throws.
//
// Lane C3b (decision 0209, taking over lane D's text work) adds the blend on a window surface. Text that
// GDI draws straight onto a shown window (GetDC, BeginPaint) differs from text on a memory DC:
//   * ClearType and gray blend through other gamma tables (gray is no longer a function of the
//     difference), and touch the whole text cell, the extent by tmHeight widened by one pixel on each
//     side, their zero-coverage pixels included;
//   * ClearType and gray keep the destination's alpha byte; mono makes the pixels it changes opaque. A
//     memory DC writes zero into every touched pixel. The tool therefore also captures both tables on a popup window it shows on a private
// desktop (CreateDesktop, never switched to, so nothing appears on the user's screen), checks the
// window rules, and records them as blend.window.
//
// Run on Windows: dotnet run --project tools/GdiGlyphs -- <output.json>
if (args.Length != 1) throw new ArgumentException("usage: GdiGlyphs <output.json>");

int[][] ranges = { new[] { 0x20, 0x7e }, new[] { 0xa0, 0xff }, new[] { 0x2013, 0x2014 }, new[] { 0x2018, 0x2019 },
    new[] { 0x201c, 0x201d }, new[] { 0x2022, 0x2022 }, new[] { 0x2026, 0x2026 }, new[] { 0x20ac, 0x20ac }, new[] { 0x2122, 0x2122 } };
// 8, 9, 10 and 12 pt at 96 DPI (9 pt, -12, is WinForms' default font), and 9 pt at 144 DPI
// (-18), the 150% scale the presenter targets. Each height costs about 70-120 KB of JSON.
int[] heights = { -11, -12, -13, -16, -18 };
var styles = new (string Face, int Weight, int Italic)[]
{
    ("Segoe UI", 400, 0), ("Segoe UI", 700, 0), ("Segoe UI", 400, 1),
    ("Microsoft Sans Serif", 400, 0), ("Microsoft Sans Serif", 700, 0), ("Tahoma", 400, 0), ("Tahoma", 700, 0)
};
var modes = new (string Name, int Quality, int Channels)[] { ("mono", 3, 1), ("gray", 4, 1), ("clearType", 5, 3) };

using var target = new Target(192, 80);
var grayBlend = Blend.Gray(target);
var clearTypeBlend = Blend.ClearType(target);
Blend windowGray, windowClearType;
using (var window = new WindowTarget(192, 80))
{
    windowGray = Blend.Gray(window, differenceOnly: false);
    windowClearType = Blend.ClearType(window);
    WindowRules.Check(window, target);
    WindowRules.CheckModel(window, windowGray, windowClearType);
}

var fonts = new List<object>();
var versions = new Dictionary<string, string>();
foreach (var (face, weight, italic) in styles)
foreach (int height in heights)
{
    var record = new Dictionary<string, object> { ["face"] = face, ["weight"] = weight, ["italic"] = italic, ["height"] = height };
    foreach (var (name, quality, channels) in modes)
    {
        IntPtr font = Native.Create(face, height, weight, italic, quality);
        IntPtr previous = Native.SelectObject(target.Dc, font);
        if (Native.Face(target.Dc) != face) throw new InvalidOperationException(face + " is not installed");
        versions.TryAdd(face, Native.FontVersion(target.Dc));
        if (name == "mono") record["decoration"] = Native.Decoration(target.Dc);
        int ascent = Native.Ascent(target.Dc);
        var stream = new MemoryStream();
        foreach (int[] range in ranges)
            for (int code = range[0]; code <= range[1]; code++)
                Glyphs.Capture(target, (char)code, ascent, name, channels, grayBlend, clearTypeBlend, stream);
        Native.SelectObject(target.Dc, previous);
        Native.DeleteObject(font);
        record[name] = Convert.ToBase64String(Deflate(stream.ToArray()));
    }
    fonts.Add(record);
}

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    source = "tools/GdiGlyphs",
    windows = Environment.OSVersion.Version.ToString(),
    fontVersions = versions,
    // Code points in glyph order: each mode blob holds one record per code point of these ranges.
    ranges,
    // Each mode blob is raw-deflated. Per glyph: sbyte left, sbyte top (pixel offsets of the
    // coverage box from the pen position and the baseline), byte width, byte height, then
    // width * height * channels coverage levels, rows top-down, channels in R, G, B order.
    glyphFormat = "deflate-raw; per glyph: int8 left, int8 top, uint8 width, uint8 height, levels[height][width][channels]",
    blend = new
    {
        // gray: for levels 2..15, 511 bytes each: |output - destination| for (text - destination) =
        // -255..255. Levels 0 and 1 leave the destination; 16 writes the text colour.
        gray = Convert.ToBase64String(grayBlend.Encode()),
        grayFormat = "levels 2..15 x diff -255..255: uint8 |output - destination|",
        // clearType: raw-deflated, for levels 0..6 (0: a zero channel of a touched pixel), text 0..255 and destination 0..255: the output
        // channel, delta-coded along the destination axis (byte differences, modulo 256).
        clearType = Convert.ToBase64String(Deflate(clearTypeBlend.Encode())),
        clearTypeFormat = "deflate-raw; levels 0..6 (0 = zero channel of a touched pixel) x text 0..255 x destination 0..255: uint8 output, delta-coded along destination",
        // The same two tables for text drawn on a window surface (decision 0209). On a window, ClearType
        // and gray touch the whole text cell and keep the destination's alpha; mono makes its pixels opaque.
        window = new
        {
            gray = Convert.ToBase64String(Deflate(windowGray.EncodeFull())),
            grayFormat = "deflate-raw; levels 0..16 x text 0..255 x destination 0..255: uint8 output, delta-coded along destination",
            clearType = Convert.ToBase64String(Deflate(windowClearType.Encode()))
        }
    },
    fonts
}, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine("Wrote " + fonts.Count + " glyph records to " + args[0]);

static byte[] Deflate(byte[] data)
{
    var output = new MemoryStream();
    using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize)) deflate.Write(data);
    return output.ToArray();
}

// Where the tool draws: a DC of Width x Height 32-bpp pixels it can fill and read back.
abstract unsafe class Surface : IDisposable
{
    public IntPtr Dc { get; protected set; }
    public int Width { get; protected set; }
    public int Height { get; protected set; }

    public void Fill(int colorRef)
    {
        IntPtr brush = Native.CreateSolidBrush(colorRef);
        IntPtr previous = Native.SelectObject(Dc, brush);
        Native.PatBlt(Dc, 0, 0, Width, Height, 0x00F00021);
        Native.SelectObject(Dc, previous);
        Native.DeleteObject(brush);
    }

    public int[] Draw(string text, int x, int y, int textColor, int destination)
    {
        Fill(destination);
        Native.SetTextColor(Dc, textColor);
        fixed (char* chars = text) Native.TextOutW(Dc, x, y, chars, text.Length);
        return Read();
    }

    // The pixels, alpha byte included, rows top-down.
    public abstract int[] Read();
    public abstract void Dispose();
}

// A 32-bpp memory DC.
sealed unsafe class Target : Surface
{
    public readonly IntPtr Bitmap, Previous;
    public Target(int width, int height)
    {
        Width = width; Height = height;
        Dc = Native.CreateCompatibleDC(IntPtr.Zero);
        Bitmap = Native.CreateBitmap(width, height, 1, 32, null);
        Previous = Native.SelectObject(Dc, Bitmap);
        Native.SetBkMode(Dc, 1); // TRANSPARENT: only the glyph coverage touches the destination
    }

    public override int[] Read()
    {
        int[] pixels = new int[Width * Height];
        int* info = stackalloc int[10];
        info[0] = 40; info[1] = Width; info[2] = -Height; info[3] = 1 | (32 << 16);
        fixed (int* p = pixels) Native.GetDIBits(Dc, Bitmap, 0, Height, p, info, 0);
        return pixels;
    }

    public override void Dispose()
    {
        Native.SelectObject(Dc, Previous);
        Native.DeleteObject(Bitmap);
        Native.DeleteDC(Dc);
    }
}

// The client DC of a borderless popup shown (without activation) on a private desktop that is never
// switched to. Read copies the client area into a DIB section with BitBlt, alpha byte included.
sealed unsafe class WindowTarget : Surface
{
    readonly IntPtr desktop, window;
    readonly Native.WindowProcedure procedure = (hwnd, message, wParam, lParam) =>
        message == 0x0014 ? 1 : message == 0x000f ? Validated(hwnd) : Native.DefWindowProcW(hwnd, message, wParam, lParam);
    static IntPtr Validated(IntPtr hwnd) { Native.ValidateRect(hwnd, null); return IntPtr.Zero; }

    public WindowTarget(int width, int height)
    {
        Width = width; Height = height;
        desktop = Native.CreateDesktopW("StandardWasmGdiGlyphs-" + Guid.NewGuid().ToString("N"), IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
        // SetThreadDesktop needs a thread without windows; the memory captures create none.
        if (desktop == IntPtr.Zero || !Native.SetThreadDesktop(desktop))
            throw new InvalidOperationException("Could not move the capture thread to a private desktop.");
        window = Native.CreatePopup(procedure, width, height);
        if (window == IntPtr.Zero) throw new InvalidOperationException("Could not create the capture window (error " + Marshal.GetLastWin32Error() + ").");
        Native.ShowWindow(window, 4); // SW_SHOWNOACTIVATE
        Native.PumpMessages();
        Dc = Native.GetDC(window);
        Native.SetBkMode(Dc, 1);
    }

    public override int[] Read()
    {
        IntPtr memory = Native.CreateCompatibleDC(Dc);
        int* info = stackalloc int[10];
        for (int i = 0; i < 10; i++) info[i] = 0;
        info[0] = 40; info[1] = Width; info[2] = -Height; info[3] = 1 | (32 << 16);
        void* bits;
        IntPtr section = Native.CreateDIBSection(memory, info, 0, &bits, IntPtr.Zero, 0);
        IntPtr previous = Native.SelectObject(memory, section);
        Native.BitBlt(memory, 0, 0, Width, Height, Dc, 0, 0, 0x00CC0020);
        int[] pixels = new int[Width * Height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = ((int*)bits)[i];
        Native.SelectObject(memory, previous);
        Native.DeleteObject(section);
        Native.DeleteDC(memory);
        return pixels;
    }

    // Writes every pixel as 0xFF000000 | colour, an opaque destination (as a themed fill leaves).
    public void FillOpaque(int rgb)
    {
        int* info = stackalloc int[10];
        for (int i = 0; i < 10; i++) info[i] = 0;
        info[0] = 40; info[1] = Width; info[2] = -Height; info[3] = 1 | (32 << 16);
        int[] pixels = Enumerable.Repeat(unchecked((int)0xff000000) | rgb, Width * Height).ToArray();
        fixed (int* p = pixels) Native.SetDIBitsToDevice(Dc, 0, 0, Width, Height, 0, 0, 0, Height, p, info, 0);
    }

    public override void Dispose()
    {
        Native.ReleaseDC(window, Dc);
        Native.DestroyWindow(window);
        Native.CloseDesktop(desktop);
    }
}

// The window-surface rules beside the tables (decision 0209): mono text is the same on a window as on a
// memory DC; the colours over an opaque destination are those over a zero-alpha one; ClearType and gray
// text keep each pixel's alpha byte, while mono text makes the pixels it changes opaque.
static class WindowRules
{
    // The window model, over every pixel of coloured samples: the text cell (the string's extent by
    // tmHeight, widened by one pixel on each side, as an OPAQUE cell is for ClearType) is touched whole,
    // its zero-coverage pixels included; outside it, only covered pixels are. A touched pixel goes
    // through the window table per channel (ClearType) or per pixel (gray), except that a ClearType pixel
    // at level 6 in all channels takes the exact text colour.
    public static void CheckModel(WindowTarget window, Blend gray, Blend clearType)
    {
        const string text = "Hello, Wg!fiAVry@MW%&";
        foreach (var (quality, blend) in new[] { (4, gray), (5, clearType) })
        {
            IntPtr font = Native.Create("Segoe UI", -16, 400, 0, quality);
            IntPtr previous = Native.SelectObject(window.Dc, font);
            var (width, height) = Native.Extent(window.Dc, text);
            int[] reference = window.Draw(text, 2, 2, 0, 0xffffff);
            bool InCell(int i) { int x = i % window.Width, y = i / window.Width; return x >= 1 && x < 2 + width + 1 && y >= 2 && y < 2 + height; }
            foreach (var (fg, bg) in new[] { (0x5ac80a, 0x781efa), (0x808080, 0x404040), (0x33ccff, 0x404040), (0x102030, 0xe0d0c0), (0xc8c8c8, 0x1e1e1e) })
            {
                int[] colored = window.Draw(text, 2, 2, fg, bg);
                for (int i = 0; i < reference.Length; i++)
                {
                    bool covered = (reference[i] & 0xffffff) != 0xffffff;
                    bool full = (reference[i] & 0xffffff) == 0;
                    for (int shift = 16; shift >= 0; shift -= 8)
                    {
                        int textChannel = (fg >> (16 - shift)) & 0xff, destinationChannel = (bg >> (16 - shift)) & 0xff;
                        int level = blend.LevelOf((reference[i] >> shift) & 0xff);
                        int expected = !covered && !InCell(i) ? destinationChannel
                            : quality == 5 && full ? textChannel
                            : blend.Output(level, textChannel, destinationChannel);
                        if (((colored[i] >> shift) & 0xff) != expected)
                            throw new InvalidOperationException("Window quality " + quality + " pixel " + i + (InCell(i) ? " (in the cell)" : "") + " for " + fg.ToString("x6") + " on " +
                                bg.ToString("x6") + ": reference " + reference[i].ToString("x8") + ", channel shift " + shift + ", expected " + expected + ", got " + ((colored[i] >> shift) & 0xff) + ".");
                    }
                }
            }
            Native.SelectObject(window.Dc, previous);
            Native.DeleteObject(font);
        }
    }

    public static void Check(WindowTarget window, Target memory)
    {
        const string text = "Hello, Wg!fiAVry@MW%&";
        foreach (int quality in new[] { 3, 4, 5 })
        {
            IntPtr font = Native.Create("Segoe UI", -16, 400, 0, quality);
            IntPtr previousWindow = Native.SelectObject(window.Dc, font), previousMemory = Native.SelectObject(memory.Dc, font);
            foreach (var (fg, bg) in new[] { (0x000000, 0xffffff), (0x102030, 0xe0d0c0), (0xffffff, 0xd47800) })
            {
                int[] plain = window.Draw(text, 2, 2, fg, bg);
                window.FillOpaque(((bg & 0xff) << 16) | (bg & 0xff00) | ((bg >> 16) & 0xff));
                Native.SetTextColor(window.Dc, fg);
                unsafe { fixed (char* chars = text) Native.TextOutW(window.Dc, 2, 2, chars, text.Length); }
                int[] opaque = window.Read();
                var outcomes = new SortedSet<string>();
                for (int i = 0; i < plain.Length; i++)
                {
                    if ((plain[i] & 0xffffff) != (opaque[i] & 0xffffff))
                        throw new InvalidOperationException("Window text over an opaque destination blends differently (quality " + quality + ").");
                    bool touched = (plain[i] & 0xffffff) != (((bg & 0xff) << 16) | (bg & 0xff00) | ((bg >> 16) & 0xff));
                    outcomes.Add((touched ? "touched" : "untouched") + " " + ((uint)plain[i] >> 24).ToString("x") + "/" + ((uint)opaque[i] >> 24).ToString("x"));
                }
                // Mono writes an opaque alpha into the pixels it changes; ClearType and gray keep the
                // destination's alpha everywhere (a memory DC writes zero into every touched pixel).
                var expected = quality == 3 ? new SortedSet<string> { "touched ff/ff", "untouched 0/ff" } : new SortedSet<string> { "touched 0/ff", "untouched 0/ff" };
                if (!outcomes.SetEquals(expected))
                    throw new InvalidOperationException("Window alpha under quality " + quality + " text is " + string.Join(", ", outcomes) + ", not " + string.Join(", ", expected) + ".");
                if (quality == 3)
                {
                    int[] onMemory = memory.Draw(text, 2, 2, fg, bg);
                    for (int i = 0; i < plain.Length; i++)
                        if ((plain[i] & 0xffffff) != (onMemory[i] & 0xffffff))
                            throw new InvalidOperationException("Mono text differs between a window and a memory DC.");
                }
            }
            Native.SelectObject(window.Dc, previousWindow);
            Native.SelectObject(memory.Dc, previousMemory);
            Native.DeleteObject(font);
        }
    }
}

sealed class Blend
{
    // Output channel for [level][text][destination].
    readonly byte[,,] table;
    readonly int maxLevel;
    Blend(int maxLevel) { this.maxLevel = maxLevel; table = new byte[maxLevel + 1, 256, 256]; }
    public int Output(int level, int text, int destination) => table[level, text, destination];

    // The coverage level a black-on-white channel value comes from.
    public int LevelOf(int value)
    {
        for (int level = maxLevel; level >= 0; level--) if (table[level, 0, 255] == value) return level == 1 && maxLevel == 16 ? 0 : level;
        throw new InvalidOperationException("Channel value " + value + " is not a black-on-white coverage level.");
    }

    // Samples every text/destination grey pair at one pixel per coverage level. sample(text, dest)
    // renders and returns one channel value per level (or -1 where no pixel has that level).
    static Blend Sample(int maxLevel, Func<int, int, int[]> sample)
    {
        var blend = new Blend(maxLevel);
        for (int text = 0; text < 256; text++)
            for (int destination = 0; destination < 256; destination++)
            {
                int[] values = sample(text, destination);
                for (int level = 0; level <= maxLevel; level++) blend.table[level, text, destination] = (byte)values[level];
            }
        for (int text = 0; text < 256; text++)
            for (int destination = 0; destination < 256; destination++)
            {
                // ClearType rows go through its gamma table even at levels 0 and 6 (see ClearType),
                // so only the gray table has exact ends.
                if (maxLevel == 16 && (blend.table[0, text, destination] != destination || blend.table[16, text, destination] != text))
                    throw new InvalidOperationException("Gray coverage 0 must keep the destination and 16 must write the text colour: text " + text + " over " + destination +
                        " gives " + blend.table[0, text, destination] + " at 0 and " + blend.table[16, text, destination] + " at 16.");
            }
        return blend;
    }

    // ANTIALIASED_QUALITY. GGO_GRAY4_BITMAP gives the level of each pixel of a string GDI renders
    // antialiased (Segoe UI 16 px is antialiased by its gasp table).
    public static unsafe Blend Gray(Surface target, bool differenceOnly = true)
    {
        const string text = "Hello, Wg!@#MW";
        IntPtr font = Native.Create("Segoe UI", -16, 400, 0, 4);
        IntPtr previous = Native.SelectObject(target.Dc, font);
        int ascent = Native.Ascent(target.Dc);
        int[] coverage = new int[target.Width * target.Height];
        int pen = 2;
        foreach (char c in text)
        {
            var (bits, left, top, width, height, stride, advance) = Native.GlyphBitmap(target.Dc, c, 5);
            for (int row = 0; row < height; row++)
                for (int column = 0; column < width; column++)
                    coverage[(2 + ascent - top + row) * target.Width + pen + left + column] += bits[row * stride + column];
            pen += advance;
        }
        int[] position = Enumerable.Repeat(-1, 17).ToArray();
        for (int i = 0; i < coverage.Length; i++) if (coverage[i] <= 16 && position[coverage[i]] < 0) position[coverage[i]] = i;
        if (position.Any(p => p < 0)) throw new InvalidOperationException("The gray sample string does not cover every level.");
        var blend = Sample(16, (fg, bg) =>
        {
            int[] pixels = target.Draw(text, 2, 2, fg * 0x010101, bg * 0x010101);
            return position.Select(p => pixels[p] & 0xff).ToArray();
        });
        Native.SelectObject(target.Dc, previous);
        Native.DeleteObject(font);
        // Decision 0117: on a memory DC the gray output depends only on the level and text - destination.
        // On a window surface it goes through a gamma table like ClearType (decision 0209), so the full
        // table is kept (EncodeFull) and this check does not apply.
        if (differenceOnly)
        for (int level = 0; level <= 16; level++)
            for (int fg = 0; fg < 256; fg++)
                for (int bg = 0; bg < 256; bg++)
                {
                    int difference = fg - bg;
                    int reference = difference >= 0 ? blend.Output(level, difference, 0) : blend.Output(level, 0, -difference) + difference;
                    if (blend.Output(level, fg, bg) - bg != reference)
                        throw new InvalidOperationException("Gray blend is not a function of (level, text - destination).");
                }
        return blend;
    }

    // ClearType. The black-on-white channel values of a ClearType string are its seven levels.
    // Windows then distinguishes three kinds of pixel (Stage 383, decision 0117):
    //   * no coverage in any channel: untouched;
    //   * level 6 in all three channels: the exact text colour;
    //   * anything else: every channel goes through the gamma table, so even a level 0 or 6 channel
    //     is quantized (64 over 128 gives 65).
    // Row 0 of the table is therefore "level 0 in a touched pixel", sampled at such a channel.
    public static Blend ClearType(Surface target)
    {
        const string text = "Hello, Wg!fiAVry@MW%&";
        IntPtr font = Native.Create("Segoe UI", -16, 400, 0, 5);
        IntPtr previous = Native.SelectObject(target.Dc, font);
        int[] reference = target.Draw(text, 2, 2, 0, 0xffffff);
        int Channel(int pixel, int shift) => (pixel >> shift) & 0xff;
        bool Untouched(int pixel) => (pixel & 0xffffff) == 0xffffff;
        bool Full(int pixel) => (pixel & 0xffffff) == 0;
        var positions = new SortedDictionary<int, (int Pixel, int Shift)>();
        for (int i = 0; i < reference.Length; i++)
        {
            if (Untouched(reference[i]) || Full(reference[i])) continue;
            for (int shift = 16; shift >= 0; shift -= 8) positions.TryAdd(Channel(reference[i], shift), (i, shift));
        }
        if (positions.Count != 7) throw new InvalidOperationException("Expected seven ClearType levels, found " + positions.Count + ".");
        // Darkest black-on-white value = level 6; 255 in a touched pixel = row 0.
        var byLevel = positions.Values.Reverse().ToArray();
        var blend = Sample(6, (fg, bg) =>
        {
            int[] pixels = target.Draw(text, 2, 2, fg * 0x010101, bg * 0x010101);
            return byLevel.Select(p => Channel(pixels[p.Pixel], p.Shift)).ToArray();
        });
        // The three pixel kinds, and per-channel independence, over every pixel of coloured samples. A
        // window surface touches the whole text cell instead (WindowRules checks it).
        if (target is not WindowTarget)
        foreach (var (fg, bg) in new[] { (0x5ac80a, 0x781efa), (0x808080, 0x404040), (0x33ccff, 0x404040), (0x102030, 0xe0d0c0) })
        {
            int[] colored = target.Draw(text, 2, 2, fg, bg);
            for (int i = 0; i < reference.Length; i++)
                for (int shift = 16; shift >= 0; shift -= 8)
                {
                    int textChannel = (fg >> (16 - shift)) & 0xff, destinationChannel = (bg >> (16 - shift)) & 0xff;
                    int expected = Untouched(reference[i]) ? destinationChannel : Full(reference[i]) ? textChannel
                        : blend.Output(LevelOfValue(byLevel, reference, Channel(reference[i], shift)), textChannel, destinationChannel);
                    if (Channel(colored[i], shift) != expected)
                        throw new InvalidOperationException("ClearType pixel " + i + " does not follow the three-kind model for " + fg.ToString("x6") + " on " + bg.ToString("x6") +
                            ": reference " + reference[i].ToString("x8") + ", channel shift " + shift + ", expected " + expected + ", got " + Channel(colored[i], shift) +
                            " (pixel " + colored[i].ToString("x8") + ").");
                }
        }
        Native.SelectObject(target.Dc, previous);
        Native.DeleteObject(font);
        return blend;
    }

    static int LevelOfValue((int Pixel, int Shift)[] byLevel, int[] reference, int value)
    {
        for (int level = 0; level < byLevel.Length; level++)
            if (((reference[byLevel[level].Pixel] >> byLevel[level].Shift) & 0xff) == value) return level;
        throw new InvalidOperationException("Channel value " + value + " is not a ClearType level.");
    }

    // Every level's (text, destination) output, delta-coded along the destination axis: ClearType's
    // format, also used for the window surface's gray table (decision 0209).
    public byte[] EncodeFull()
    {
        var data = new List<byte>();
        for (int level = 0; level <= maxLevel; level++)
            for (int fg = 0; fg < 256; fg++)
            {
                int previous = 0;
                for (int bg = 0; bg < 256; bg++) { data.Add((byte)(Output(level, fg, bg) - previous)); previous = Output(level, fg, bg); }
            }
        return data.ToArray();
    }

    public byte[] Encode()
    {
        if (maxLevel == 16)
        {
            var bytes = new List<byte>();
            for (int level = 2; level <= 15; level++)
                for (int difference = -255; difference <= 255; difference++)
                    bytes.Add((byte)Math.Abs(difference >= 0 ? Output(level, difference, 0) : Output(level, 0, -difference) + difference));
            return bytes.ToArray();
        }
        var data = new List<byte>();
        for (int level = 0; level <= 6; level++)
            for (int fg = 0; fg < 256; fg++)
            {
                int previous = 0;
                for (int bg = 0; bg < 256; bg++) { data.Add((byte)(Output(level, fg, bg) - previous)); previous = Output(level, fg, bg); }
            }
        return data.ToArray();
    }
}

static class Glyphs
{
    const int PenX = 48, PenY = 8;

    // Renders one glyph black on white, finds its coverage box, inverts each channel to a level
    // and appends the record. A second render one pixel to the right checks that coverage does not
    // depend on x.
    public static void Capture(Target target, char c, int ascent, string mode, int channels, Blend gray, Blend clearType, Stream output)
    {
        string text = c.ToString();
        int[] pixels = target.Draw(text, PenX, PenY, 0, 0xffffff);
        int[] shifted = target.Draw(text, PenX + 1, PenY, 0, 0xffffff);
        int w = target.Width, h = target.Height;
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if ((pixels[y * w + x] & 0xffffff) != (x + 1 < w ? shifted[y * w + x + 1] & 0xffffff : 0xffffff))
                    throw new InvalidOperationException("Glyph U+" + ((int)c).ToString("X4") + " coverage depends on its x position.");
                if ((pixels[y * w + x] & 0xffffff) == 0xffffff) continue;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            }
        if (maxX < 0) { output.Write(new byte[] { 0, 0, 0, 0 }); return; }
        if (minX == 0 || minY == 0 || maxX == w - 1 || maxY == h - 1) throw new InvalidOperationException("Glyph U+" + ((int)c).ToString("X4") + " touches the capture edge.");
        int width = maxX - minX + 1, height = maxY - minY + 1;
        output.WriteByte((byte)(sbyte)(minX - PenX));
        output.WriteByte((byte)(sbyte)(minY - (PenY + ascent)));
        output.WriteByte(checked((byte)width));
        output.WriteByte(checked((byte)height));
        for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                int pixel = pixels[y * w + x];
                int r = (pixel >> 16) & 0xff, g = (pixel >> 8) & 0xff, b = pixel & 0xff;
                if (channels == 1)
                {
                    if (r != g || g != b) throw new InvalidOperationException(mode + " glyph U+" + ((int)c).ToString("X4") + " is not grey.");
                    output.WriteByte((byte)(mode == "mono" ? (r == 0 ? 1 : r == 255 ? 0 : throw new InvalidOperationException("Mono glyph has a grey pixel.")) : gray.LevelOf(r)));
                }
                else
                {
                    output.WriteByte((byte)clearType.LevelOf(r));
                    output.WriteByte((byte)clearType.LevelOf(g));
                    output.WriteByte((byte)clearType.LevelOf(b));
                }
            }
    }
}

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
    // Decision 0209's window surface.
    public delegate IntPtr WindowProcedure(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr attributes);
    [DllImport("user32", SetLastError = true)] public static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32")] public static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32")] public static extern IntPtr DefWindowProcW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32")] public static extern int ValidateRect(IntPtr hwnd, int* rect);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32")] public static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32")] static extern bool PeekMessageW(int* message, IntPtr hwnd, uint first, uint last, uint remove);
    [DllImport("user32")] static extern IntPtr DispatchMessageW(int* message);
    [DllImport("user32")] public static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("kernel32")] static extern IntPtr GetModuleHandleW(char* name);
    [DllImport("gdi32")] public static extern IntPtr CreateDIBSection(IntPtr dc, int* info, int usage, void** bits, IntPtr section, int offset);
    [DllImport("gdi32")] public static extern int BitBlt(IntPtr dc, int x, int y, int width, int height, IntPtr source, int sx, int sy, int rop);
    [DllImport("gdi32")] public static extern int SetDIBitsToDevice(IntPtr dc, int x, int y, int width, int height, int sx, int sy, int start, int lines, int* bits, int* info, int usage);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WindowClass
    {
        public uint Style;
        public IntPtr Procedure;
        public int ClassExtra, WindowExtra;
        public IntPtr Instance, Icon, Cursor, Background;
        public string? MenuName, ClassName;
    }
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassW(ref WindowClass definition);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowExW(int extended, string kind, IntPtr name, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr module, IntPtr value);

    static readonly List<WindowProcedure> procedures = new();
    // A borderless WS_POPUP of the given client size at (0, 0), hidden until shown.
    public static IntPtr CreatePopup(WindowProcedure procedure, int width, int height)
    {
        procedures.Add(procedure);
        IntPtr module = GetModuleHandleW(null);
        var type = new WindowClass { Procedure = Marshal.GetFunctionPointerForDelegate(procedure), Instance = module, ClassName = "StandardWasmGdiGlyphs" };
        if (RegisterClassW(ref type) == 0)
            throw new InvalidOperationException("Could not register the capture window class (error " + Marshal.GetLastWin32Error() + ").");
        return CreateWindowExW(0, "StandardWasmGdiGlyphs", IntPtr.Zero, 0x80000000, 0, 0, width, height, IntPtr.Zero, IntPtr.Zero, module, IntPtr.Zero);
    }

    public static void PumpMessages()
    {
        int* message = stackalloc int[8];
        while (PeekMessageW(message, IntPtr.Zero, 0, 0, 1)) DispatchMessageW(message);
    }
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr CreateBitmap(int width, int height, int planes, int bitCount, void* bits);
    [DllImport("gdi32")] public static extern IntPtr CreateSolidBrush(int color);
    [DllImport("gdi32")] public static extern int DeleteDC(IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32")] public static extern int DeleteObject(IntPtr value);
    [DllImport("gdi32")] public static extern int PatBlt(IntPtr dc, int x, int y, int width, int height, int rop);
    [DllImport("gdi32")] public static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32")] public static extern int SetTextColor(IntPtr dc, int color);
    [DllImport("gdi32")] public static extern int TextOutW(IntPtr dc, int x, int y, char* text, int count);
    [DllImport("gdi32")] public static extern int GetDIBits(IntPtr dc, IntPtr bitmap, int start, int lines, int* bits, int* info, int usage);
    [DllImport("gdi32")] static extern int GetTextMetricsW(IntPtr dc, int* metric);
    [DllImport("gdi32")] static extern int GetGlyphOutlineW(IntPtr dc, int c, int format, int* metrics, int size, byte* buffer, int* matrix);
    [DllImport("gdi32")] static extern int GetOutlineTextMetricsW(IntPtr dc, int size, byte* metric);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern int GetTextFaceW(IntPtr dc, int count, char[] face);
    [DllImport("gdi32")] static extern uint GetFontData(IntPtr dc, uint table, uint offset, byte[]? buffer, uint length);

    // Character set 1 (DEFAULT_CHARSET) and the given lfQuality.
    public static IntPtr Create(string face, int height, int weight, int italic, int quality)
    {
        var font = new LogFont { Height = height, Weight = weight, Italic = (byte)italic, Charset = 1, Quality = (byte)quality, FaceName = face };
        return CreateFontIndirectW(ref font);
    }

    // OUTLINETEXTMETRICW (x86 and x64 agree up to the trailing name offsets): otmEMSquare at 96,
    // otmsStrikeoutSize, otmsStrikeoutPosition, otmsUnderscoreSize and otmsUnderscorePosition at
    // 184..199. Positions are above the baseline, so an underline position is negative.
    public static object Decoration(IntPtr dc)
    {
        byte* metric = stackalloc byte[512];
        if (GetOutlineTextMetricsW(dc, 512, metric) == 0) throw new InvalidOperationException("GetOutlineTextMetricsW failed");
        int Int(int offset) => *(int*)(metric + offset);
        if (Int(96) != 2048) throw new InvalidOperationException("Unexpected otmEMSquare " + Int(96) + "; the layout assumption is wrong.");
        return new { strikeoutSize = Int(184), strikeoutPosition = Int(188), underscoreSize = Int(192), underscorePosition = Int(196) };
    }

    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern int GetTextExtentPoint32W(IntPtr dc, string text, int count, out long size);
    // The string's GetTextExtentPoint32W width and the font's tmHeight.
    public static (int Width, int Height) Extent(IntPtr dc, string text)
    {
        GetTextExtentPoint32W(dc, text, text.Length, out long size);
        int* metric = stackalloc int[15];
        GetTextMetricsW(dc, metric);
        return ((int)(size & 0xffffffff), metric[0]);
    }

    public static int Ascent(IntPtr dc)
    {
        int* metric = stackalloc int[15];
        if (GetTextMetricsW(dc, metric) == 0) throw new InvalidOperationException("GetTextMetricsW failed");
        return metric[1];
    }

    // A GGO_GRAY*_BITMAP glyph: levels, the box offset from the pen and baseline, and the advance.
    public static (byte[] Bits, int Left, int Top, int Width, int Height, int Stride, int Advance) GlyphBitmap(IntPtr dc, char c, int format)
    {
        int* metrics = stackalloc int[5];
        int* matrix = stackalloc int[4];
        matrix[0] = 1 << 16; matrix[1] = 0; matrix[2] = 0; matrix[3] = 1 << 16;
        int size = GetGlyphOutlineW(dc, c, format, metrics, 0, null, matrix);
        byte[] bits = new byte[Math.Max(size, 1)];
        fixed (byte* buffer = bits) GetGlyphOutlineW(dc, c, format, metrics, size, buffer, matrix);
        int width = size > 0 ? metrics[0] : 0, height = size > 0 ? metrics[1] : 0;
        return (bits, metrics[2], metrics[3], width, height, (width + 3) / 4 * 4, (short)metrics[4]);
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
        const uint head = 0x64616568;
        byte[] table = new byte[8];
        if (GetFontData(dc, head, 0, table, 8) != 8) return "unknown";
        int revision = (table[4] << 24) | (table[5] << 16) | (table[6] << 8) | table[7];
        return (revision / 65536.0).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
    }
}
