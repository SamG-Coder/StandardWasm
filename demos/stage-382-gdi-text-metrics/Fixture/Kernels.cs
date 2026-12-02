using System;

namespace GdiFixture
{
    // Stage 382 (issue #330, lane D of #329): GDI text measurement with Windows parity for the
    // faces WinForms uses. GetTextMetricsW and GetTextExtentPoint32W must return exactly what
    // Windows returns for Segoe UI at the sizes 9 pt produces at 96-192 DPI, for bold and italic,
    // and for Microsoft Sans Serif and Tahoma, through the Windows-captured metrics snapshot.
    public static unsafe class Kernels
    {
        const int DefaultGuiFontIndex = 17;

        static long Mix(long hash, long value) => unchecked(hash * 1000003 + value);

        static IntPtr Font(string face, int height, int weight, int italic)
        {
            LogFont logFont = new LogFont();
            logFont.Height = height;
            logFont.Weight = weight;
            logFont.Italic = (byte)italic;
            logFont.CharSet = 1;
            for (int i = 0; i < face.Length; i++) logFont.FaceName[i] = face[i];
            return Gdi.CreateFontIndirectW(&logFont);
        }

        static long Metrics(IntPtr dc)
        {
            TextMetric metric = new TextMetric();
            long result = Gdi.GetTextMetricsW(dc, &metric);
            result = Mix(result, metric.Height); result = Mix(result, metric.Ascent); result = Mix(result, metric.Descent);
            result = Mix(result, metric.InternalLeading); result = Mix(result, metric.ExternalLeading);
            result = Mix(result, metric.AveCharWidth); result = Mix(result, metric.MaxCharWidth); result = Mix(result, metric.Weight);
            result = Mix(result, metric.Overhang); result = Mix(result, metric.DigitizedAspectX);
            result = Mix(result, metric.FirstChar); result = Mix(result, metric.LastChar); result = Mix(result, metric.DefaultChar);
            result = Mix(result, metric.BreakChar); result = Mix(result, metric.Italic); result = Mix(result, metric.PitchAndFamily);
            return Mix(result, metric.CharSet);
        }

        static long Extent(IntPtr dc, string text)
        {
            Size size = new Size();
            int ok;
            fixed (char* characters = text) ok = Gdi.GetTextExtentPoint32W(dc, (ushort*)characters, text.Length, &size);
            return (ok * 10000L + size.Width) * 1000 + size.Height;
        }

        static long Measure(string face, int height, int weight, int italic)
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr font = Font(face, height, weight, italic);
            IntPtr previous = Gdi.SelectObject(dc, font);
            long result = Metrics(dc);
            result = Mix(result, Extent(dc, "Hello, World!"));
            result = Mix(result, Extent(dc, "AVATAR WAVE Type fi ffi"));
            result = Mix(result, Extent(dc, "0123456789 +-*/=()[]{}"));
            result = Mix(result, Extent(dc, "The quick brown fox jumps over the lazy dog."));
            result = Mix(result, Extent(dc, "ÄÖÜ äöü ß éè Łąż"));
            result = Mix(result, Extent(dc, "–—… € ™ ‘’“”"));
            result = Mix(result, Extent(dc, "&OK"));
            result = Mix(result, Extent(dc, ""));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            Gdi.DeleteDC(dc);
            return result;
        }

        // 9 pt Segoe UI at 96, 120, 144 and 192 DPI, the default WinForms font.
        public static long SegoeUi9Point96Dpi() => Measure("Segoe UI", -12, 400, 0);
        public static long SegoeUi9Point120Dpi() => Measure("Segoe UI", -15, 400, 0);
        public static long SegoeUi9Point144Dpi() => Measure("Segoe UI", -18, 400, 0);
        public static long SegoeUi9Point192Dpi() => Measure("Segoe UI", -24, 400, 0);
        public static long SegoeUiSmall() => Measure("Segoe UI", -8, 400, 0);
        public static long SegoeUiBold() => Measure("Segoe UI", -12, 700, 0);
        public static long SegoeUiItalic() => Measure("Segoe UI", -12, 400, 1);
        public static long SegoeUiBoldItalic() => Measure("Segoe UI", -16, 700, 1);
        // FW_DONTCARE and a face name in another case resolve to the same regular face.
        public static long SegoeUiDefaultWeight() => Measure("segoe ui", -12, 0, 0);
        // 8.25 pt Microsoft Sans Serif, the .NET Framework WinForms default font.
        public static long MicrosoftSansSerif() => Measure("Microsoft Sans Serif", -11, 400, 0);
        public static long MicrosoftSansSerifBold() => Measure("Microsoft Sans Serif", -14, 700, 0);
        public static long Tahoma() => Measure("Tahoma", -11, 400, 0);

        // DEFAULT_GUI_FONT is "MS Shell Dlg", which Windows substitutes with Microsoft Sans Serif.
        public static long DefaultGuiFont()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr previous = Gdi.SelectObject(dc, Gdi.GetStockObject(DefaultGuiFontIndex));
            ushort* face = stackalloc ushort[40];
            long result = Gdi.GetTextFaceW(dc, 40, face);
            for (int i = 0; i < 20; i++) result = Mix(result, face[i]);
            result = Mix(result, Gdi.GetTextFaceW(dc, 5, face));                         // truncated
            for (int i = 0; i < 6; i++) result = Mix(result, face[i]);
            result = Mix(result, Gdi.GetTextFaceW(dc, 0, null));
            result = Mix(result, Metrics(dc));
            result = Mix(result, Extent(dc, "Hello, World!"));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteDC(dc);
            return result;
        }

        // The System font every new DC starts with: its metrics, though not its text widths.
        public static long SystemFontMetrics()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            ushort* face = stackalloc ushort[16];
            long result = Gdi.GetTextFaceW(dc, 16, face);
            for (int i = 0; i < 8; i++) result = Mix(result, face[i]);
            result = Mix(result, Metrics(dc));
            Gdi.DeleteDC(dc);
            return result;
        }

        public static long TextColorsAndModes()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            long result = Gdi.GetTextColor(dc);
            result = Mix(result, Gdi.GetBkColor(dc));
            result = Mix(result, Gdi.GetBkMode(dc));
            result = Mix(result, Gdi.GetTextAlign(dc));
            result = Mix(result, Gdi.SetTextColor(dc, 0x00102030));
            result = Mix(result, Gdi.SetBkColor(dc, 0x00405060));
            result = Mix(result, Gdi.SetBkMode(dc, 1));
            result = Mix(result, Gdi.SetBkMode(dc, 3));                                   // invalid
            result = Mix(result, Gdi.SetTextAlign(dc, 24));                               // TA_BASELINE
            result = Mix(result, Gdi.GetTextColor(dc));
            result = Mix(result, Gdi.GetBkColor(dc));
            result = Mix(result, Gdi.GetBkMode(dc));
            result = Mix(result, Gdi.GetTextAlign(dc));
            Gdi.DeleteDC(dc);
            return result;
        }
    }
}
