using System;
using System.Runtime.InteropServices;

namespace GdiFixture
{
    [StructLayout(LayoutKind.Sequential)]
    public struct DrawTextParams { public int Size, TabLength, LeftMargin, RightMargin, LengthDrawn; }

    // CsWin32's PWSTR: one char* field, built by an implicit conversion.
    public readonly unsafe struct PWSTR
    {
        internal readonly char* Value;
        internal PWSTR(char* value) => Value = value;
        public static implicit operator PWSTR(char* value) => new PWSTR(value);
    }

    [Flags]
    public enum DRAW_TEXT_FORMAT : uint
    {
        DT_SINGLELINE = 0x20, DT_CALCRECT = 0x400, DT_NOPREFIX = 0x800, DT_END_ELLIPSIS = 0x8000, DT_MODIFYSTRING = 0x10000
    }

    // WinForms' hand-written PInvoke.DrawTextEx(HDC, ReadOnlySpan<char>, ...) (System.Windows.Forms.Primitives),
    // over CsWin32's DrawTextEx(HDC, PWSTR, int, RECT*, DRAW_TEXT_FORMAT, DRAWTEXTPARAMS*).
    public static unsafe class PInvoke
    {
        [DllImport("USER32.dll", ExactSpelling = true, EntryPoint = "DrawTextExW")]
        static extern int DrawTextEx(IntPtr hdc, PWSTR lpchText, int cchText, Rect* lprc, DRAW_TEXT_FORMAT format, DrawTextParams* lpdtp);

        public static int DrawTextEx(IntPtr hdc, ReadOnlySpan<char> lpchText, Rect* lprc, DRAW_TEXT_FORMAT format, DrawTextParams* lpdtp)
        {
            lpdtp->Size = sizeof(DrawTextParams);
            fixed (char* text = lpchText)
                return DrawTextEx(hdc, text, lpchText.Length, lprc, format, lpdtp);
        }
    }

    // Stage 674 (issue #329, lane C2): the pinned ReadOnlySpan<char> reaches DrawTextExW's lpchText, which the API
    // only reads unless DT_MODIFYSTRING is set. Each kernel draws into a 32-bpp memory bitmap (no window is shown)
    // and returns an FNV-1a hash of its pixels mixed with the return values, rectangles and LengthDrawn.
    public static unsafe class Kernels
    {
        const int Whiteness = 0x00FF0062, Transparent = 1;

        static long Mix(long hash, long value) => unchecked(hash * 1000003 + value);

        static long MixRect(long hash, Rect* rect)
        {
            hash = Mix(hash, rect->Left); hash = Mix(hash, rect->Top);
            hash = Mix(hash, rect->Right); return Mix(hash, rect->Bottom);
        }

        static IntPtr Begin(int width, int height, out IntPtr font, out IntPtr previous)
        {
            IntPtr dc = Canvas.Open(width, height);
            Gdi.PatBlt(dc, 0, 0, width, height, Whiteness);
            LogFont logFont = new LogFont { Height = -12, Weight = 400, CharSet = 1 };
            Faces.Write(&logFont, "Segoe UI");
            font = Gdi.CreateFontIndirectW(&logFont);
            previous = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, Transparent);
            return dc;
        }

        static long End(IntPtr dc, IntPtr font, IntPtr previous, long result)
        {
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(font);
            return Mix(Canvas.Close(), result);
        }

        // lengthDrawn: whether uiLengthDrawn joins the hash. The GDI host reports a different count than Windows
        // under DT_END_ELLIPSIS (a host gap tracked on #329), which the pin under test cannot affect.
        static long Draw(IntPtr dc, ReadOnlySpan<char> text, int top, DRAW_TEXT_FORMAT format, long result,
            int margin = 3, bool lengthDrawn = true)
        {
            Rect rect = new Rect { Left = 2, Top = top, Right = 118, Bottom = top + 16 };
            DrawTextParams parameters = new DrawTextParams { LeftMargin = margin };
            result = Mix(result, PInvoke.DrawTextEx(dc, text, &rect, format, &parameters));
            result = MixRect(result, &rect);
            return lengthDrawn ? Mix(result, parameters.LengthDrawn) : result;
        }

        // A span over a string, a slice of one and a span over an array: managed views lent as read-only copies.
        public static long ManagedViews()
        {
            IntPtr dc = Begin(120, 52, out IntPtr font, out IntPtr previous);
            long result = Draw(dc, "Span over a string".AsSpan(), 0, DRAW_TEXT_FORMAT.DT_SINGLELINE, 0);
            result = Draw(dc, "[[a sliced label]]".AsSpan(2, 14), 17, DRAW_TEXT_FORMAT.DT_SINGLELINE, result);
            char[] array = { 'c', 'h', 'a', 'r', '[', ']', ' ', 'v', 'i', 'e', 'w' };
            result = Draw(dc, new ReadOnlySpan<char>(array), 34, DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_NOPREFIX, result);
            return End(dc, font, previous, result);
        }

        // DT_CALCRECT measures without drawing, and DT_END_ELLIPSIS without DT_MODIFYSTRING leaves the text alone.
        public static long MeasureAndEllipsis()
        {
            IntPtr dc = Begin(120, 36, out IntPtr font, out IntPtr previous);
            long result = Draw(dc, "Measured".AsSpan(), 0, DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_CALCRECT, 0);
            string longText = "A label far too long for its rectangle";
            result = Draw(dc, longText.AsSpan(), 18, DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_END_ELLIPSIS, result,
                lengthDrawn: false);
            return End(dc, font, previous, Mix(result, longText[longText.Length - 1]));
        }

        // A span over native memory is pinned at its own address, so DT_MODIFYSTRING's write lands where the CLR's does.
        public static long NativeViewModifyString()
        {
            IntPtr dc = Begin(120, 20, out IntPtr font, out IntPtr previous);
            string source = "A native label far too long to fit";
            char* buffer = stackalloc char[source.Length + 4];
            for (int i = 0; i < source.Length; i++) buffer[i] = source[i];
            long result = Draw(dc, new ReadOnlySpan<char>(buffer, source.Length), 0, DRAW_TEXT_FORMAT.DT_SINGLELINE |
                DRAW_TEXT_FORMAT.DT_END_ELLIPSIS | DRAW_TEXT_FORMAT.DT_MODIFYSTRING, 0, lengthDrawn: false);
            for (int i = 0; i < source.Length + 4; i++) result = Mix(result, buffer[i]);
            return End(dc, font, previous, result);
        }

        // DT_MODIFYSTRING over a managed array: the CLR writes the ellipsized text into the array. A read-only copy
        // cannot publish that write, so the pin traps (unreachable) before drawing.
        public static long ManagedViewModifyString()
        {
            IntPtr dc = Begin(120, 20, out IntPtr font, out IntPtr previous);
            string source = "A managed label far too long to fit";
            char[] array = new char[source.Length];
            for (int i = 0; i < source.Length; i++) array[i] = source[i];
            long result = Draw(dc, new ReadOnlySpan<char>(array), 0, DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_END_ELLIPSIS |
                DRAW_TEXT_FORMAT.DT_MODIFYSTRING, 0, lengthDrawn: false);
            for (int i = 0; i < array.Length; i++) result = Mix(result, array[i]);
            return End(dc, font, previous, result);
        }
    }
}
