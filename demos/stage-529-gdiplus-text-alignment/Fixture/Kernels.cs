using System;
using System.Runtime.InteropServices;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 529 (lane D of #329, decision 0230): GDI+ DrawString in layout rectangles, as WinForms
    // draws a label's text: near, center and far alignment in both directions. GDI+ aligns the
    // line's MeasureString box, then moves a center or far line by half or all of the hinted line's
    // shortfall from its target width. Mono and ClearType (SystemDefault drawn first), both layouts,
    // fractional rectangles. Every kernel draws into a 32-bpp memory DC (no window) and mixes the
    // GetDIBits pixel hash into its result.
    public static unsafe class Kernels
    {
        [DllImport("gdiplus")] static extern int GdipCreateFontFamilyFromName(char* name, IntPtr collection, IntPtr* family);
        [DllImport("gdiplus")] static extern int GdipDeleteFontFamily(IntPtr family);
        [DllImport("gdiplus")] static extern int GdipCreateFont(IntPtr family, float size, int style, int unit, IntPtr* font);
        [DllImport("gdiplus")] static extern int GdipDeleteFont(IntPtr font);
        [DllImport("gdiplus")] static extern int GdipStringFormatGetGenericTypographic(IntPtr* format);
        [DllImport("gdiplus")] static extern int GdipStringFormatGetGenericDefault(IntPtr* format);
        [DllImport("gdiplus")] static extern int GdipCreateStringFormat(int flags, int language, IntPtr* format);
        [DllImport("gdiplus")] static extern int GdipCloneStringFormat(IntPtr format, IntPtr* clone);
        [DllImport("gdiplus")] static extern int GdipDeleteStringFormat(IntPtr format);
        [DllImport("gdiplus")] static extern int GdipSetStringFormatAlign(IntPtr format, int align);
        [DllImport("gdiplus")] static extern int GdipSetStringFormatLineAlign(IntPtr format, int align);
        [DllImport("gdiplus")] static extern int GdipDrawString(IntPtr graphics, char* text, int length, IntPtr font, float* layout,
            IntPtr format, IntPtr brush);

        const int SystemDefault = 0, SingleBitPerPixelGridFit = 1, ClearTypeGridFit = 5;

        static IntPtr Solid(int argb)
        {
            IntPtr* slot = stackalloc IntPtr[1];
            GdipCreateSolidFill(argb, slot);
            return slot[0];
        }
        static IntPtr Family(string name)
        {
            IntPtr* slot = stackalloc IntPtr[1];
            slot[0] = IntPtr.Zero;
            fixed (char* text = name) GdipCreateFontFamilyFromName(text, IntPtr.Zero, slot);
            return slot[0];
        }
        static IntPtr Font(IntPtr family, float size, int style, int unit)
        {
            IntPtr* slot = stackalloc IntPtr[1];
            slot[0] = IntPtr.Zero;
            GdipCreateFont(family, size, style, unit, slot);
            return slot[0];
        }
        static IntPtr Typographic()
        {
            IntPtr* slot = stackalloc IntPtr[1];
            GdipStringFormatGetGenericTypographic(slot);
            return slot[0];
        }
        static long DrawIn(long result, IntPtr g, string text, IntPtr font, float x, float y, float width, float height, IntPtr format, IntPtr brush)
        {
            float* layout = stackalloc float[4];
            layout[0] = x; layout[1] = y; layout[2] = width; layout[3] = height;
            fixed (char* chars = text) return Mix(result, GdipDrawString(g, chars, text.Length, font, layout, format, brush));
        }
        static long Finish(IntPtr g, long result)
        {
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }
        // A format with an alignment pair: typographic (a GenericTypographic clone) or default.
        static IntPtr Aligned(bool typographic, int align, int lineAlign)
        {
            IntPtr* slot = stackalloc IntPtr[1];
            if (typographic) { IntPtr* generic = stackalloc IntPtr[1]; GdipStringFormatGetGenericTypographic(generic); GdipCloneStringFormat(generic[0], slot); }
            else GdipCreateStringFormat(0, 0, slot);
            GdipSetStringFormatAlign(slot[0], align);
            GdipSetStringFormatLineAlign(slot[0], lineAlign);
            return slot[0];
        }

        // Nine alignments of a word in 3 x 3 fractional cells, per em size and layout.
        static long Grid(int hint, bool typographic, string[] words)
        {
            long result = Start();
            IntPtr g = Open(420, 420, 0xffffff);
            GdipSetTextRenderingHint(g, SystemDefault);
            IntPtr family = Family("Segoe UI"), black = Solid(unchecked((int)0xff000000));
            int[] ems = { 11, 12, 16 };
            for (int e = 0; e < ems.Length; e++)
            {
                GdipSetTextRenderingHint(g, hint);
                IntPtr font = Font(family, ems[e], 0, 2);
                for (int cell = 0; cell < 9; cell++)
                {
                    IntPtr format = Aligned(typographic, cell % 3, cell / 3);
                    float x = 3.3f + 135 * (cell % 3) + 0.17f * e, y = 4.6f + 45 * (cell / 3) + 135 * e;
                    result = DrawIn(result, g, words[(cell + e) % words.Length], font, x, y, 120.45f + e, 38.7f - e, format, black);
                    GdipDeleteStringFormat(format);
                }
                GdipDeleteFont(font);
            }
            GdipDeleteBrush(black);
            GdipDeleteFontFamily(family);
            return Finish(g, result);
        }

        public static long MonoTypographic() => Grid(SingleBitPerPixelGridFit, true, new[] { "OK", "Cancel", "label1", "button1", "Apply", "Hello, World!" });
        public static long ClearTypeTypographic() => Grid(SystemDefault, true, new[] { "OK", "Cancel", "label1", "button1", "Apply", "Hello, World!" });
        public static long ClearTypeDefault() => Grid(ClearTypeGridFit, false, new[] { "OK", "Cancel", "Apply", "File", "Edit", "Help" });
        public static long MonoDefault() => Grid(SingleBitPerPixelGridFit, false, new[] { "OK", "Cancel", "Apply", "File", "Edit", "Help" });
    }
}
