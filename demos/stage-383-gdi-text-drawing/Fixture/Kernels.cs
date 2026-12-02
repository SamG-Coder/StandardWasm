using System;
using System.Runtime.InteropServices;

namespace GdiFixture
{
    [StructLayout(LayoutKind.Sequential)]
    public struct DrawTextParams { public int Size, TabLength, LeftMargin, RightMargin, LengthDrawn; }

    public static unsafe class Text
    {
        [DllImport("gdi32")] public static extern int TextOutW(IntPtr dc, int x, int y, ushort* text, int count);
        [DllImport("gdi32")] public static extern int ExtTextOutW(IntPtr dc, int x, int y, int options, Rect* rect, ushort* text, int count, int* dx);
        [DllImport("user32")] public static extern int DrawTextW(IntPtr dc, ushort* text, int count, Rect* rect, int format);
        [DllImport("user32")] public static extern int DrawTextExW(IntPtr dc, ushort* text, int count, Rect* rect, int format, DrawTextParams* parameters);
    }

    // Stage 383 (issue #329, lane D): GDI text drawing. Each kernel draws text into a 32-bpp
    // memory bitmap (no window is shown) and returns an FNV-1a hash of its GetDIBits pixels mixed
    // with the calls' return values, rectangles and modified strings. The browser host must match
    // Windows bit for bit: glyph coverage and blending come from the Windows glyph snapshot
    // (tools/GdiGlyphs, decision 0117), layout from the metrics snapshot (decision 0116).
    public static unsafe class Kernels
    {
        const int Whiteness = 0x00FF0062, Patcopy = 0x00F00021;
        const int Transparent = 1, Opaque = 2;
        const int Default = 0, NonAntialiased = 3, Antialiased = 4, ClearType = 5;
        const int TaUpdateCp = 1, TaRight = 2, TaCenter = 6, TaBottom = 8, TaBaseline = 24;
        const int EtoOpaque = 2, EtoClipped = 4;
        const int DtCenter = 1, DtRight = 2, DtVCenter = 4, DtBottom = 8, DtWordBreak = 0x10, DtSingleLine = 0x20,
            DtExpandTabs = 0x40, DtTabStop = 0x80, DtNoClip = 0x100, DtCalcRect = 0x400, DtNoPrefix = 0x800,
            DtPathEllipsis = 0x4000, DtEndEllipsis = 0x8000, DtModifyString = 0x10000, DtWordEllipsis = 0x40000,
            DtHidePrefix = 0x100000, DtPrefixOnly = 0x200000;

        static long Mix(long hash, long value) => unchecked(hash * 1000003 + value);

        static IntPtr Font(string face, int height, int weight, int italic, int quality)
        {
            LogFont logFont = new LogFont { Height = height, Weight = weight, Italic = (byte)italic, CharSet = 1, Quality = (byte)quality };
            Faces.Write(&logFont, face);
            return Gdi.CreateFontIndirectW(&logFont);
        }

        static IntPtr DecoratedFont(string face, int height, int underline, int strikeOut)
        {
            LogFont logFont = new LogFont { Height = height, Weight = 400, Underline = (byte)underline, StrikeOut = (byte)strikeOut, CharSet = 1 };
            Faces.Write(&logFont, face);
            return Gdi.CreateFontIndirectW(&logFont);
        }

        // A white canvas: CreateBitmap starts black.
        static IntPtr White(int width, int height)
        {
            IntPtr dc = Canvas.Open(width, height);
            Gdi.PatBlt(dc, 0, 0, width, height, Whiteness);
            return dc;
        }

        static void Background(IntPtr dc, int left, int top, int right, int bottom, int color)
        {
            IntPtr brush = Gdi.CreateSolidBrush(color);
            Rect rect = new Rect { Left = left, Top = top, Right = right, Bottom = bottom };
            Gdi.FillRect(dc, &rect, brush);
            Gdi.DeleteObject(brush);
        }

        static int Out(IntPtr dc, int x, int y, string text)
        {
            fixed (char* characters = text) return Text.TextOutW(dc, x, y, (ushort*)characters, text.Length);
        }

        static long MixRect(long hash, Rect* rect)
        {
            hash = Mix(hash, rect->Left); hash = Mix(hash, rect->Top);
            hash = Mix(hash, rect->Right); return Mix(hash, rect->Bottom);
        }

        // DrawTextW on a rectangle; mixes the return value and the (possibly updated) rectangle.
        static long Draw(IntPtr dc, string text, int left, int top, int right, int bottom, int format)
        {
            Rect rect = new Rect { Left = left, Top = top, Right = right, Bottom = bottom };
            int height;
            fixed (char* characters = text) height = Text.DrawTextW(dc, (ushort*)characters, text.Length, &rect, format);
            return MixRect(height, &rect);
        }

        // DT_MODIFYSTRING writes the shortened text back: a buffer with room for the ellipsis.
        static long DrawModified(IntPtr dc, string text, int left, int top, int right, int bottom, int format)
        {
            ushort* buffer = stackalloc ushort[text.Length + 8];
            for (int i = 0; i < text.Length + 8; i++) buffer[i] = i < text.Length ? text[i] : (ushort)0;
            Rect rect = new Rect { Left = left, Top = top, Right = right, Bottom = bottom };
            long result = Text.DrawTextW(dc, buffer, text.Length, &rect, format | DtModifyString);
            result = MixRect(result, &rect);
            for (int i = 0; i < text.Length + 8; i++) result = Mix(result, buffer[i]);
            return result;
        }

        // Segoe UI 9 pt, WinForms' default font, at DEFAULT_QUALITY: ClearType with Windows'
        // default font smoothing, black on white over a transparent background.
        public static long ClearTypeText()
        {
            IntPtr dc = White(180, 44);
            IntPtr font = Font("Segoe UI", -12, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, Transparent);
            long result = Out(dc, 3, 3, "Hello, World! fi AV Wg");
            result = Mix(result, Out(dc, 3, 22, "0123456789 äöü ß € ‘quoted’ …"));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // OPAQUE mode fills the text cell with the background color; colored text blends per
        // channel over it, and over a dark destination in TRANSPARENT mode.
        public static long OpaqueAndColoredText()
        {
            IntPtr dc = White(170, 48);
            Background(dc, 0, 0, 170, 48, 0x404040);
            IntPtr font = Font("Segoe UI", -12, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetTextColor(dc, 0x0000c0);
            Gdi.SetBkColor(dc, 0x80ffff);
            long result = Out(dc, 4, 4, "Opaque cell: Save As…");
            Gdi.SetBkMode(dc, Transparent);
            Gdi.SetTextColor(dc, 0x33ccff);
            result = Mix(result, Out(dc, 4, 24, "Transparent on gray"));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // lfQuality selects the rasterizer: one-bit, 17-level antialiased or ClearType.
        public static long QualityModes()
        {
            IntPtr dc = White(150, 84);
            Gdi.SetBkMode(dc, Transparent);
            int[] qualities = { NonAntialiased, Antialiased, ClearType, 1, 2 };
            long result = 0;
            for (int i = 0; i < qualities.Length; i++)
            {
                IntPtr font = Font("Segoe UI", -16, 400, 0, qualities[i]);
                IntPtr previous = Gdi.SelectObject(dc, font);
                result = Mix(result, Out(dc, 2, 2 + 16 * i, "Quality WAg&"));
                Gdi.SelectObject(dc, previous);
                Gdi.DeleteObject(font);
            }
            return Mix(Canvas.Close(), result);
        }

        // DEFAULT_GUI_FONT (MS Shell Dlg -> Microsoft Sans Serif 8 pt), Tahoma bold, Segoe UI
        // italic in OPAQUE mode (its overhang reaches past the cell) and Segoe UI 12 pt bold.
        public static long FacesAndStyles()
        {
            IntPtr dc = White(190, 76);
            long result = 0;
            IntPtr previous = Gdi.SelectObject(dc, Gdi.GetStockObject(17));
            Gdi.SetBkMode(dc, Transparent);
            result = Mix(result, Out(dc, 2, 2, "DEFAULT_GUI_FONT: OK Cancel"));
            IntPtr tahoma = Font("Tahoma", -13, 700, 0, Default);
            Gdi.SelectObject(dc, tahoma);
            result = Mix(result, Out(dc, 2, 18, "Tahoma bold 10 pt"));
            IntPtr italic = Font("Segoe UI", -13, 400, 1, Default);
            Gdi.SelectObject(dc, italic);
            Gdi.SetBkMode(dc, Opaque);
            Gdi.SetBkColor(dc, 0xe0e0e0);
            result = Mix(result, Out(dc, 2, 36, "Italic overhang fj"));
            IntPtr bold = Font("Segoe UI", -16, 700, 0, Default);
            Gdi.SelectObject(dc, bold);
            Gdi.SetBkMode(dc, Transparent);
            result = Mix(result, Out(dc, 2, 54, "Segoe UI Bold"));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(tahoma); Gdi.DeleteObject(italic); Gdi.DeleteObject(bold);
            return Mix(Canvas.Close(), result);
        }

        // SetTextAlign: horizontal and vertical reference points, and TA_UPDATECP, which draws at
        // the current position and advances it by the text width.
        public static long TextAlignment()
        {
            IntPtr dc = White(160, 80);
            IntPtr font = Font("Segoe UI", -12, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, Transparent);
            long result = Gdi.SetTextAlign(dc, TaCenter | TaBaseline);
            result = Mix(result, Out(dc, 80, 16, "centered on baseline"));
            result = Mix(result, Gdi.SetTextAlign(dc, TaRight | TaBottom));
            result = Mix(result, Out(dc, 156, 38, "right, bottom"));
            result = Mix(result, Gdi.SetTextAlign(dc, TaUpdateCp));
            Gdi.MoveToEx(dc, 4, 44, null);
            result = Mix(result, Out(dc, 999, 999, "first "));
            result = Mix(result, Out(dc, 999, 999, "then second"));
            Point position = new Point();
            Gdi.GetCurrentPositionEx(dc, &position);
            result = Mix(Mix(result, position.X), position.Y);
            result = Mix(result, Gdi.SetTextAlign(dc, TaUpdateCp | TaRight));
            Gdi.MoveToEx(dc, 150, 62, null);
            result = Mix(result, Out(dc, 0, 0, "leftward"));
            Gdi.GetCurrentPositionEx(dc, &position);
            result = Mix(Mix(result, position.X), position.Y);
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // ExtTextOutW: ETO_OPAQUE fills its rectangle with the background color, ETO_CLIPPED clips
        // the text to it, and lpDx replaces the advances.
        public static long ExtTextOut()
        {
            IntPtr dc = White(170, 64);
            IntPtr font = Font("Segoe UI", -12, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkColor(dc, 0xffe0c0);
            Gdi.SetBkMode(dc, Transparent);
            Rect clip = new Rect { Left = 10, Top = 4, Right = 70, Bottom = 14 };
            long result;
            fixed (char* text = "Clipped and opaque") result = Text.ExtTextOutW(dc, 6, 2, EtoOpaque | EtoClipped, &clip, (ushort*)text, 18, null);
            Rect fillOnly = new Rect { Left = 100, Top = 4, Right = 160, Bottom = 12 };
            result = Mix(result, Text.ExtTextOutW(dc, 0, 0, EtoOpaque, &fillOnly, null, 0, null));
            int* spacing = stackalloc int[6];
            for (int i = 0; i < 6; i++) spacing[i] = 9 + i;
            fixed (char* text = "SPACED") result = Mix(result, Text.ExtTextOutW(dc, 4, 22, 0, null, (ushort*)text, 6, spacing));
            Gdi.SetBkMode(dc, Opaque);
            fixed (char* text = "opaque with dx") result = Mix(result, Text.ExtTextOutW(dc, 4, 42, 0, null, (ushort*)text, 6, spacing));
            Rect wide = new Rect { Left = 90, Top = 40, Right = 168, Bottom = 62 };
            fixed (char* text = "both") result = Mix(result, Text.ExtTextOutW(dc, 96, 42, EtoOpaque, &wide, (ushort*)text, 4, null));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // Text through a clip region and shifted window and viewport origins.
        public static long ClippedAndOffsetText()
        {
            IntPtr dc = White(120, 40);
            IntPtr font = Font("Segoe UI", -16, 700, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, Opaque);
            Gdi.SetBkColor(dc, 0xc0ffc0);
            Gdi.SetWindowOrgEx(dc, 10, 5, null);
            Gdi.SetViewportOrgEx(dc, 2, 3, null);
            Gdi.IntersectClipRect(dc, 20, 10, 100, 30);
            Gdi.ExcludeClipRect(dc, 50, 12, 60, 28);
            Gdi.SetROP2(dc, 7); // text ignores the mix mode
            long result = Out(dc, 12, 6, "Clipped text");
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // DrawTextW single-line placement and its return value (the text height, or the offset of
        // the text's bottom from the rectangle's top for DT_VCENTER and DT_BOTTOM).
        public static long DrawTextPlacement()
        {
            IntPtr dc = White(160, 100);
            IntPtr font = Font("Segoe UI", -12, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, Transparent);
            long result = Draw(dc, "Left top", 4, 4, 156, 30, DtSingleLine);
            result = Mix(result, Draw(dc, "Centered", 4, 4, 156, 30, DtSingleLine | DtCenter | DtVCenter));
            result = Mix(result, Draw(dc, "Bottom right", 4, 4, 156, 30, DtSingleLine | DtRight | DtBottom));
            Gdi.SetBkMode(dc, Opaque);
            Gdi.SetBkColor(dc, 0xd0d0ff);
            result = Mix(result, Draw(dc, "Opaque, clipped by the rectangle", 4, 40, 90, 56, DtSingleLine | DtCenter));
            result = Mix(result, Draw(dc, "No clip past the edge", 100, 60, 130, 76, DtSingleLine | DtNoClip));
            result = Mix(result, Draw(dc, "Line one\r\nLine two\nthree", 4, 60, 96, 100, 0));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // DT_CALCRECT measures without drawing: the rectangle grows or shrinks to fit the text.
        public static long DrawTextCalcRect()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr font = Font("Segoe UI", -12, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            long result = Draw(dc, "Single line", 10, 10, 20, 20, DtCalcRect | DtSingleLine);
            result = Mix(result, Draw(dc, "The quick brown fox jumps over the lazy dog, twice over.", 0, 0, 100, 0, DtCalcRect | DtWordBreak));
            result = Mix(result, Draw(dc, "Line one\r\nLine two is longer\nthree", 5, 5, 6, 6, DtCalcRect));
            result = Mix(result, Draw(dc, "", 3, 3, 50, 50, DtCalcRect));
            result = Mix(result, Draw(dc, "&Prefixed &&", 0, 0, 0, 0, DtCalcRect | DtSingleLine));
            result = Mix(result, Draw(dc, "&Prefixed &&", 0, 0, 0, 0, DtCalcRect | DtSingleLine | DtNoPrefix));
            result = Mix(result, Draw(dc, "Supercalifragilisticexpialidocious word", 0, 0, 60, 0, DtCalcRect | DtWordBreak));
            result = Mix(result, Draw(dc, "Centered calc", 10, 10, 200, 40, DtCalcRect | DtCenter | DtSingleLine));
            result = Mix(result, Draw(dc, "tab\there", 0, 0, 0, 0, DtCalcRect | DtExpandTabs | DtSingleLine));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            Gdi.DeleteDC(dc);
            return result;
        }

        // DT_WORDBREAK wraps at spaces and breaks a word longer than the line.
        public static long DrawTextWordBreak()
        {
            IntPtr dc = White(150, 110);
            IntPtr font = Font("Segoe UI", -12, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, Transparent);
            long result = Draw(dc, "The quick brown fox jumps over the lazy dog, then naps in the sun.", 4, 4, 146, 60, DtWordBreak);
            result = Mix(result, Draw(dc, "Centered wrapped text block", 4, 56, 100, 90, DtWordBreak | DtCenter));
            result = Mix(result, Draw(dc, "Antidisestablishmentarianism", 4, 90, 80, 108, DtWordBreak));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // End, path and word ellipses, with DT_MODIFYSTRING returning the shortened text.
        public static long DrawTextEllipsis()
        {
            IntPtr dc = White(150, 70);
            IntPtr font = Font("Segoe UI", -12, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, Transparent);
            long result = DrawModified(dc, "A label that is far too long", 4, 2, 110, 18, DtSingleLine | DtEndEllipsis);
            result = Mix(result, DrawModified(dc, "C:\\Program Files\\Vendor\\Application\\settings.json", 4, 20, 140, 36, DtSingleLine | DtPathEllipsis));
            result = Mix(result, DrawModified(dc, "Word ellipsis keeps whole words", 4, 38, 100, 54, DtSingleLine | DtWordEllipsis));
            result = Mix(result, Draw(dc, "Fits fine", 4, 54, 140, 70, DtSingleLine | DtEndEllipsis));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // Mnemonic prefixes: & underlines the next character, && is a literal ampersand.
        public static long DrawTextPrefixes()
        {
            IntPtr dc = White(130, 100);
            IntPtr font = Font("Segoe UI", -12, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, Transparent);
            long result = Draw(dc, "&File", 4, 2, 120, 18, DtSingleLine);
            result = Mix(result, Draw(dc, "Save &As... A&&B", 4, 18, 120, 34, DtSingleLine));
            result = Mix(result, Draw(dc, "&No prefix", 4, 34, 120, 50, DtSingleLine | DtNoPrefix));
            result = Mix(result, Draw(dc, "&Hidden prefix", 4, 50, 120, 66, DtSingleLine | DtHidePrefix));
            result = Mix(result, Draw(dc, "Pr&efix only", 4, 66, 120, 82, DtSingleLine | DtPrefixOnly));
            result = Mix(result, Draw(dc, "Trailing &", 4, 82, 120, 98, DtSingleLine));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // Tabs: DT_EXPANDTABS stops every 8 average character widths; DT_TABSTOP takes the count
        // from the format's high byte; DrawTextExW takes it and the margins from DRAWTEXTPARAMS.
        public static long DrawTextTabs()
        {
            IntPtr dc = White(180, 70);
            IntPtr font = Font("Segoe UI", -12, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, Transparent);
            long result = Draw(dc, "a\tb\tc", 2, 2, 178, 18, DtSingleLine | DtExpandTabs);
            result = Mix(result, Draw(dc, "a\tb\tc", 2, 18, 178, 34, DtSingleLine | DtExpandTabs | DtTabStop | (4 << 8)));
            DrawTextParams parameters = new DrawTextParams { Size = 20, TabLength = 3, LeftMargin = 6, RightMargin = 10 };
            Rect rect = new Rect { Left = 2, Top = 36, Right = 178, Bottom = 52 };
            string text = "x\ty\tz with margins";
            fixed (char* characters = text)
                result = Mix(result, Text.DrawTextExW(dc, (ushort*)characters, text.Length, &rect, DtSingleLine | DtExpandTabs | DtTabStop, &parameters));
            result = MixRect(result, &rect);
            result = Mix(result, parameters.LengthDrawn);
            Rect right = new Rect { Left = 2, Top = 52, Right = 178, Bottom = 68 };
            fixed (char* characters = text)
                result = Mix(result, Text.DrawTextExW(dc, (ushort*)characters, text.Length, &right, DtSingleLine | DtRight | DtExpandTabs | DtTabStop, &parameters));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // WinForms' default font at 150% (144 DPI): Segoe UI 9 pt is 18 pixels, regular and bold,
        // through TextOutW and a wrapped DrawTextW.
        public static long HighDpiText()
        {
            IntPtr dc = White(240, 90);
            IntPtr font = Font("Segoe UI", -18, 400, 0, Default);
            IntPtr previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, Transparent);
            long result = Out(dc, 4, 2, "Segoe UI 9 pt at 150%: Wg Ä €");
            result = Mix(result, Draw(dc, "OK  &Cancel  The quick brown fox jumps over the lazy dog.", 4, 28, 236, 88, DtWordBreak));
            IntPtr bold = Font("Segoe UI", -18, 700, 0, Default);
            Gdi.SelectObject(dc, bold);
            result = Mix(result, Out(dc, 150, 2, "Bold"));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font); Gdi.DeleteObject(bold);
            return Mix(Canvas.Close(), result);
        }

        // Underlined and struck-out fonts draw their lines from the font's outline metrics.
        public static long UnderlineAndStrikeOut()
        {
            IntPtr dc = White(140, 60);
            Gdi.SetBkMode(dc, Transparent);
            IntPtr underline = DecoratedFont("Segoe UI", -12, 1, 0);
            IntPtr previous = Gdi.SelectObject(dc, underline);
            long result = Out(dc, 4, 2, "Underlined link");
            IntPtr strike = DecoratedFont("Segoe UI", -16, 0, 1);
            Gdi.SelectObject(dc, strike);
            Gdi.SetTextColor(dc, 0x2020c0);
            result = Mix(result, Out(dc, 4, 20, "Struck out"));
            IntPtr both = DecoratedFont("Tahoma", -11, 1, 1);
            Gdi.SelectObject(dc, both);
            Gdi.SetBkMode(dc, Opaque);
            result = Mix(result, Out(dc, 4, 42, "Both lines"));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(underline); Gdi.DeleteObject(strike); Gdi.DeleteObject(both);
            return Mix(Canvas.Close(), result);
        }
    }
}
