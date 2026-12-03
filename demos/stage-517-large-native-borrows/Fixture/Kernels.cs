namespace LargeNativeBorrows
{
    // The shapes of CsWin32's LOGFONTW and NONCLIENTMETRICSW (504 bytes on x86), as
    // System.Windows.Forms.SystemInformation.GetMenuFontForDpi fills them.
    public unsafe struct FaceName
    {
        public fixed char Value[32];
    }

    public struct LogFont
    {
        public int Height, Width, Escapement, Orientation, Weight;
        public byte Italic, Underline, StrikeOut, CharSet, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
        public FaceName FaceName;
    }

    public struct NonClientMetrics
    {
        public uint Size;
        public int BorderWidth, ScrollWidth, ScrollHeight, CaptionWidth, CaptionHeight;
        public LogFont CaptionFont;
        public int SmallCaptionWidth, SmallCaptionHeight;
        public LogFont SmallCaptionFont;
        public int MenuWidth, MenuHeight;
        public LogFont MenuFont, StatusFont, MessageFont;
        public int PaddedBorderWidth;
    }

    public static unsafe class Kernels
    {
        // The callee reads what the caller set and fills the rest, like SystemParametersInfoForDpi.
        private static void Fill(ref NonClientMetrics metrics, int dpi)
        {
            metrics.MenuHeight = (int)metrics.Size / 8 + dpi / 96;
            metrics.MenuFont.Height = -12 * dpi / 96;
            metrics.MenuFont.Weight = 400;
            metrics.MenuFont.CharSet = 1;
            metrics.MessageFont.Italic = 1;
            metrics.PaddedBorderWidth = metrics.BorderWidth + 4;
        }

        // Writes the face names through the slot's address after the borrow, as GDI fills them.
        private static int Face(NonClientMetrics* metrics)
        {
            metrics->MenuFont.FaceName.Value[0] = 'S';
            metrics->MessageFont.FaceName.Value[31] = 'z';
            return metrics->MenuFont.FaceName.Value[0] * 256 + metrics->MessageFont.FaceName.Value[31] + metrics->MessageFont.Italic;
        }

        // The smallest body: the code buffer is sized from the IL, so a short method has the least slack
        // for the whole-slot load and write-back.
        public static int MinimalBorrow()
        {
            NonClientMetrics metrics = default;
            Fill(ref metrics, 96);
            return (&metrics)->MenuHeight;
        }

        // GetMenuFontForDpi's shape: a sized local lent by ref, then read through its address.
        public static long BorrowedMetrics()
        {
            NonClientMetrics metrics = new NonClientMetrics { Size = (uint)sizeof(NonClientMetrics), BorderWidth = 1 };
            Fill(ref metrics, 144);
            NonClientMetrics* pointer = &metrics;
            return pointer->Size * 1000000L + pointer->MenuHeight * 10000L + (pointer->MenuFont.Height + 100) * 100L +
                pointer->PaddedBorderWidth + Face(pointer) * 100000000000L;
        }

        // The same borrow twice, so both loads and both write-backs share one function.
        public static long BorrowedTwice()
        {
            NonClientMetrics metrics = new NonClientMetrics { Size = 504 };
            Fill(ref metrics, 96);
            Fill(ref metrics, 192);
            NonClientMetrics* pointer = &metrics;
            return pointer->MenuHeight * 1000L + pointer->MenuFont.Weight + pointer->MenuFont.CharSet;
        }
    }
}
