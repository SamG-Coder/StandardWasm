using System;
using System.Runtime.InteropServices;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 526 (lane D of #329, decision 0230): GDI+ DrawString with SingleBitPerPixelGridFit, as
    // Graphics.DrawString draws at a point. Every kernel draws into a 32-bpp memory DC (no window)
    // and mixes the GetDIBits pixel hash into its result, so Edge must match Windows bit for bit.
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

        const int SingleBitPerPixelGridFit = 1, AntiAlias = 4;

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

        static readonly string[] Words = { "OK", "Cancel", "File", "Edit", "View", "Help", "button1", "label1", "Form1", "WWWW",
            "iiiiiiiiiiiiiiiiiiii", "mmmmmmmmmm", "Hello,World!", "Apply" };

        // Segoe UI regular, bold and italic at every captured size, GenericTypographic, at integer
        // and fractional origins.
        public static long SegoeTypographic()
        {
            long result = Start();
            IntPtr g = Open(420, 300, 0xffffff);
            GdipSetTextRenderingHint(g, SingleBitPerPixelGridFit);
            IntPtr family = Family("Segoe UI"), black = Solid(unchecked((int)0xff000000)), format = Typographic();
            int[] ems = { 11, 12, 13, 16, 18 };
            float y = 2;
            for (int style = 0; style < 3; style++)
                for (int e = 0; e < ems.Length; e++)
                {
                    IntPtr font = Font(family, ems[e], style, 2);
                    float x = 2 + 0.3f * e;
                    for (int w = 0; w < Words.Length; w += 3) { result = Draw(result, g, Words[(w + style) % Words.Length], font, x, y + 0.25f * (w % 3), format, black); x += 90; }
                    GdipDeleteFont(font);
                    y += ems[e] + 4.5f;
                }
            GdipDeleteBrush(black);
            GdipDeleteFontFamily(family);
            return Finish(g, result);
        }

        // The default format (null and GenericDefault): em/6 padding, tracked fitting. Lines the model
        // declines there (an excess of 2 or more, such as "button1" at 11 px) are named errors.
        public static long SegoeDefault()
        {
            long result = Start();
            IntPtr g = Open(420, 120, 0xffffff);
            GdipSetTextRenderingHint(g, SingleBitPerPixelGridFit);
            IntPtr* slot = stackalloc IntPtr[1];
            GdipStringFormatGetGenericDefault(slot);
            IntPtr family = Family("Segoe UI"), brush = Solid(unchecked((int)0xff202080));
            int[] ems = { 11, 12, 16 };
            string[] words = { "OK", "File", "View", "Help", "Edit", "Form1", "Apply", "Yes", "No", "Tools", "Save", "Close" };
            float y = 2;
            for (int e = 0; e < ems.Length; e++)
            {
                IntPtr font = Font(family, ems[e], 0, 2);
                float x = 1.5f;
                for (int w = 0; w < 4; w++) { result = Draw(result, g, words[w * 3 + e], font, x, y, w % 2 == 0 ? IntPtr.Zero : slot[0], brush); x += 100; }
                GdipDeleteFont(font);
                y += ems[e] + 8;
            }
            GdipDeleteBrush(brush);
            GdipDeleteFontFamily(family);
            return Finish(g, result);
        }

        // Microsoft Sans Serif and Tahoma (WinForms' classic faces), regular and Tahoma bold, and
        // WinForms' 8.25 pt and 9 pt sizes given in points.
        public static long OtherFaces()
        {
            long result = Start();
            IntPtr g = Open(420, 200, 0xf0f0f0);
            GdipSetTextRenderingHint(g, SingleBitPerPixelGridFit);
            IntPtr black = Solid(unchecked((int)0xff000000)), format = Typographic();
            IntPtr sans = Family("Microsoft Sans Serif"), tahoma = Family("Tahoma");
            float y = 2;
            int[] ems = { 11, 13, 16 };
            for (int e = 0; e < ems.Length; e++)
            {
                IntPtr a = Font(sans, ems[e], 0, 2), b = Font(tahoma, ems[e], 0, 2), c = Font(tahoma, ems[e], 1, 2);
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

        // Colored brushes over a colored background, a clip, and empty text.
        public static long ColorsAndClip()
        {
            long result = Start();
            IntPtr g = Open(200, 60, 0x406080);
            GdipSetTextRenderingHint(g, SingleBitPerPixelGridFit);
            IntPtr family = Family("Segoe UI"), font = Font(family, 12, 0, 2), format = Typographic();
            IntPtr red = Solid(unchecked((int)0xffff4020)), white = Solid(unchecked((int)0xffffffff));
            result = Draw(result, g, "Cancel", font, 3, 3, format, red);
            result = Draw(result, g, "Apply", font, 80, 3, format, white);
            result = Mix(result, GdipSetClipRect(g, 10, 30, 30, 8, 0));
            result = Draw(result, g, "WWWW", font, 3, 25, format, white);
            result = Draw(result, g, "", font, 3, 40, format, white);
            GdipDeleteBrush(red); GdipDeleteBrush(white);
            GdipDeleteFont(font);
            GdipDeleteFontFamily(family);
            return Finish(g, result);
        }

        // Antialiased text: not implemented by the browser host yet (a named error there).
        public static long AntiAliasedText()
        {
            long result = Start();
            IntPtr g = Open(40, 20, 0xffffff);
            GdipSetTextRenderingHint(g, AntiAlias);
            IntPtr family = Family("Segoe UI"), font = Font(family, 12, 0, 2), black = Solid(unchecked((int)0xff000000));
            result = Draw(result, g, "OK", font, 2, 2, Typographic(), black);
            GdipDeleteBrush(black);
            GdipDeleteFont(font);
            GdipDeleteFontFamily(family);
            return Finish(g, result);
        }
    }
}
