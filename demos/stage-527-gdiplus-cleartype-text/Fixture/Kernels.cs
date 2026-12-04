using System;
using System.Runtime.InteropServices;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 527 (lane D of #329, decision 0230): GDI+ ClearType text, ClearTypeGridFit and the default
    // SystemDefault hint, as WinForms draws with Graphics.DrawString over a DC. GDI+ fixes what
    // SystemDefault means at the process's first text drawing, so every kernel draws SystemDefault
    // first (as WinForms does): it then means ClearType. Every kernel draws into a 32-bpp memory DC
    // (no window) and mixes the GetDIBits pixel hash into its result.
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

        const int SystemDefault = 0, ClearTypeGridFit = 5;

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

        static readonly string[] Words = { "OK", "Cancel", "File", "Edit", "View", "Help", "label1", "Form1", "WWWW",
            "iiiiiiiiiiiiiiiiiiii", "mmmmmmmmmm", "Hello,World!", "Apply", "Tools" };

        // SystemDefault first, then both hints: Segoe UI regular, bold and italic at the captured sizes
        // (italic 12 px is excluded from the ClearType capture), GenericTypographic, fractional origins.
        public static long SegoeClearType()
        {
            long result = Start();
            IntPtr g = Open(420, 300, 0xffffff);
            IntPtr family = Family("Segoe UI"), black = Solid(unchecked((int)0xff000000)), format = Typographic();
            int[] ems = { 11, 12, 13, 16, 18 };
            float y = 2;
            for (int style = 0; style < 3; style++)
                for (int e = 0; e < ems.Length; e++)
                {
                    if (style == 2 && ems[e] == 12) continue;
                    IntPtr font = Font(family, ems[e], style, 2);
                    float x = 2 + 0.3f * e;
                    for (int w = 0; w < Words.Length; w += 3)
                    {
                        GdipSetTextRenderingHint(g, w % 2 == 0 ? SystemDefault : ClearTypeGridFit);
                        result = Draw(result, g, Words[(w + style) % Words.Length], font, x, y + 0.25f * (w % 3), format, black);
                        x += 90;
                    }
                    GdipDeleteFont(font);
                    y += ems[e] + 4.5f;
                }
            GdipDeleteBrush(black);
            GdipDeleteFontFamily(family);
            return Finish(g, result);
        }

        // Colored text over colored backgrounds (GDI+'s blend table), the default format, and a clip.
        public static long ColorsDefaultAndClip()
        {
            long result = Start();
            IntPtr g = Open(320, 80, 0x406080);
            GdipSetTextRenderingHint(g, SystemDefault);
            IntPtr family = Family("Segoe UI"), font = Font(family, 12, 0, 2), format = Typographic();
            IntPtr red = Solid(unchecked((int)0xffff4020)), white = Solid(unchecked((int)0xffffffff)), dark = Solid(unchecked((int)0xff102030));
            result = Draw(result, g, "Cancel", font, 3, 3, format, red);
            result = Draw(result, g, "Apply", font, 80, 3, format, white);
            result = Draw(result, g, "Help", font, 150.5f, 3.5f, IntPtr.Zero, white);
            IntPtr* light = stackalloc IntPtr[1];
            GdipCreateSolidFill(unchecked((int)0xffe0d0c0), light);
            result = Mix(result, GdipFillRectangle(g, light[0], 200, 0, 120, 40));
            result = Draw(result, g, "Form1", font, 205, 5, IntPtr.Zero, dark);
            result = Draw(result, g, "label1", font, 255, 5, format, red);
            result = Mix(result, GdipSetClipRect(g, 10, 30, 30, 8, 0));
            result = Draw(result, g, "WWWW", font, 3, 25, format, white);
            GdipDeleteBrush(red); GdipDeleteBrush(white); GdipDeleteBrush(dark); GdipDeleteBrush(light[0]);
            GdipDeleteFont(font);
            GdipDeleteFontFamily(family);
            return Finish(g, result);
        }

        // Microsoft Sans Serif and Tahoma (WinForms' classic faces) and 9 pt / 8.25 pt fonts, with
        // SystemDefault (MS Sans Serif 12 px and Tahoma 11 px are excluded from the ClearType capture).
        public static long OtherFaces()
        {
            long result = Start();
            IntPtr g = Open(420, 200, 0xf0f0f0);
            GdipSetTextRenderingHint(g, SystemDefault);
            IntPtr black = Solid(unchecked((int)0xff000000)), format = Typographic();
            IntPtr sans = Family("Microsoft Sans Serif"), tahoma = Family("Tahoma");
            float y = 2;
            int[] ems = { 11, 13, 16 };
            for (int e = 0; e < ems.Length; e++)
            {
                IntPtr a = Font(sans, ems[e], 0, 2), b = Font(tahoma, ems[e] == 11 ? 12 : ems[e], 0, 2), c = Font(tahoma, ems[e], 1, 2);
                result = Draw(result, g, "Cancel", a, 2, y, format, black);
                result = Draw(result, g, "button1", b, 100, y, format, black);
                result = Draw(result, g, "Apply", c, 200, y, format, black);
                result = Draw(result, g, "File", a, 300.5f, y + 0.5f, IntPtr.Zero, black);
                GdipDeleteFont(a); GdipDeleteFont(b); GdipDeleteFont(c);
                y += ems[e] + 6;
            }
            IntPtr segoe = Family("Segoe UI");
            IntPtr nine = Font(segoe, 9, 0, 3), eight = Font(sans, 8.25f, 0, 3);
            result = Draw(result, g, "label1", nine, 2, y, IntPtr.Zero, black);
            result = Draw(result, g, "Form1", eight, 120, y, IntPtr.Zero, black);
            GdipDeleteFont(nine); GdipDeleteFont(eight);
            GdipDeleteFontFamily(segoe); GdipDeleteFontFamily(sans); GdipDeleteFontFamily(tahoma);
            GdipDeleteBrush(black);
            return Finish(g, result);
        }
    }
}
