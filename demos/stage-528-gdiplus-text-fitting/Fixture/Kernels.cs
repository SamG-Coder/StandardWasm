using System;
using System.Runtime.InteropServices;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 528 (lane D of #329, decision 0230): GDI+'s line fitting with spaces. When a grid-fitted
    // line is wider than its ideal width, GDI+ takes the excess from the last glyph, then from the
    // spaces (spread evenly, each down to half its ideal width), then from the glyphs before the
    // last. Lines with several spaces, mono and ClearType, GenericTypographic, at fractional origins.
    // SystemDefault is drawn first, so it means ClearType. Every kernel draws into a 32-bpp memory
    // DC (no window) and mixes the GetDIBits pixel hash into its result.
    public static unsafe class Kernels
    {
        [DllImport("gdiplus")] static extern int GdipCreateFontFamilyFromName(char* name, IntPtr collection, IntPtr* family);
        [DllImport("gdiplus")] static extern int GdipDeleteFontFamily(IntPtr family);
        [DllImport("gdiplus")] static extern int GdipCreateFont(IntPtr family, float size, int style, int unit, IntPtr* font);
        [DllImport("gdiplus")] static extern int GdipDeleteFont(IntPtr font);
        [DllImport("gdiplus")] static extern int GdipStringFormatGetGenericTypographic(IntPtr* format);
        [DllImport("gdiplus")] static extern int GdipStringFormatGetGenericDefault(IntPtr* format);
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
        static long Draw(long result, IntPtr g, string text, IntPtr font, float x, float y, IntPtr format, IntPtr brush)
        {
            float* layout = stackalloc float[4];
            layout[0] = x; layout[1] = y; layout[2] = 0; layout[3] = 0;
            fixed (char* chars = text) return Mix(result, GdipDrawString(g, chars, text.Length, font, layout, format, brush));
        }
        static long Finish(IntPtr g, long result)
        {
            result = Mix(result, GdipDeleteGraphics(g));
            Stop();
            return Mix(result, Canvas.Close());
        }

        static readonly string[] Lines = { "Hello, World! AV fi", "OK Cancel Apply Help", "The quick brown fox jumps", "a b c d e f g h",
            "i i i i i i i i i i i i", "ii ii ii ii ii ii ii ii", "l l l l l l l", "Hellooooooo World", "File Edit View Tools Help",
            "Click the button to continue.", "Name: label1 Value: 42", "iiiiiiiiii iiiiiiiiii" };

        static long Lines_(int[] hints, string face, int[] ems, int style, bool narrow = true)
        {
            long result = Start();
            IntPtr g = Open(420, 40 + 30 * ems.Length * hints.Length, 0xffffff);
            GdipSetTextRenderingHint(g, SystemDefault);
            IntPtr family = Family(face), black = Solid(unchecked((int)0xff000000)), format = Typographic();
            float y = 2;
            foreach (int hint in hints)
                foreach (int em in ems)
                {
                    GdipSetTextRenderingHint(g, hint);
                    IntPtr font = Font(family, em, style, 2);
                    for (int l = 0; l < Lines.Length; l += 2)
                    {
                        // Lines of narrow i's fall short of their ideal width by 12 pixels or more in
                        // Microsoft Sans Serif, where GDI+ may widen them (a named error, decision 0230).
                        if (!narrow && Lines[l + 1][0] == 'i' && Lines[l + 1][1] == 'i') { result = Draw(result, g, Lines[l], font, 2.4f, y, format, black); y += em + 3; continue; }
                        result = Draw(result, g, Lines[l], font, 2.4f, y, format, black);
                        result = Draw(result, g, Lines[l + 1], font, 210.6f, y + 0.5f, format, black);
                        y += em + 3;
                    }
                    GdipDeleteFont(font);
                }
            GdipDeleteBrush(black);
            GdipDeleteFontFamily(family);
            return Finish(g, result);
        }

        public static long SegoeRegular() => Lines_(new[] { SystemDefault, SingleBitPerPixelGridFit }, "Segoe UI", new[] { 11, 12 }, 0);
        public static long SegoeLarger() => Lines_(new[] { ClearTypeGridFit, SingleBitPerPixelGridFit }, "Segoe UI", new[] { 16, 18 }, 0);
        public static long SegoeBold() => Lines_(new[] { SystemDefault, SingleBitPerPixelGridFit }, "Segoe UI", new[] { 11, 12 }, 1);
        public static long Tahoma() => Lines_(new[] { SystemDefault, SingleBitPerPixelGridFit }, "Tahoma", new[] { 13, 16 }, 0);
        public static long SansSerif() => Lines_(new[] { SystemDefault, SingleBitPerPixelGridFit }, "Microsoft Sans Serif", new[] { 11, 16 }, 0, false);
    }
}
