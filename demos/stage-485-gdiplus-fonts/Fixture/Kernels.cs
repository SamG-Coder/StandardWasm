using System;
using System.Runtime.InteropServices;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 485 (lane D2 of #329, decision 0149): GDI+ fonts and font families, as WinForms binds
    // them at startup. Each kernel records what GDI+ reports into Canvas.Captured, which the oracle
    // keeps as evidence, and returns its hash. Graphics come from memory DCs only.
    public static unsafe class Kernels
    {
        [DllImport("gdiplus")] static extern int GdipCreateFontFamilyFromName(char* name, IntPtr collection, IntPtr* family);
        [DllImport("gdiplus")] static extern int GdipDeleteFontFamily(IntPtr family);
        [DllImport("gdiplus")] static extern int GdipCloneFontFamily(IntPtr family, IntPtr* clone);
        [DllImport("gdiplus")] static extern int GdipGetFamilyName(IntPtr family, char* name, short language);
        [DllImport("gdiplus")] static extern int GdipGetGenericFontFamilySansSerif(IntPtr* family);
        [DllImport("gdiplus")] static extern int GdipGetGenericFontFamilySerif(IntPtr* family);
        [DllImport("gdiplus")] static extern int GdipGetGenericFontFamilyMonospace(IntPtr* family);
        [DllImport("gdiplus")] static extern int GdipIsStyleAvailable(IntPtr family, int style, int* available);
        [DllImport("gdiplus")] static extern int GdipGetEmHeight(IntPtr family, int style, short* value);
        [DllImport("gdiplus")] static extern int GdipGetCellAscent(IntPtr family, int style, short* value);
        [DllImport("gdiplus")] static extern int GdipGetCellDescent(IntPtr family, int style, short* value);
        [DllImport("gdiplus")] static extern int GdipGetLineSpacing(IntPtr family, int style, short* value);
        [DllImport("gdiplus")] static extern int GdipCreateFont(IntPtr family, float size, int style, int unit, IntPtr* font);
        [DllImport("gdiplus")] static extern int GdipCreateFontFromLogfontW(IntPtr hdc, byte* logfont, IntPtr* font);
        [DllImport("gdiplus")] static extern int GdipCloneFont(IntPtr font, IntPtr* clone);
        [DllImport("gdiplus")] static extern int GdipDeleteFont(IntPtr font);
        [DllImport("gdiplus")] static extern int GdipGetFamily(IntPtr font, IntPtr* family);
        [DllImport("gdiplus")] static extern int GdipGetFontSize(IntPtr font, float* size);
        [DllImport("gdiplus")] static extern int GdipGetFontUnit(IntPtr font, int* unit);
        [DllImport("gdiplus")] static extern int GdipGetFontStyle(IntPtr font, int* style);
        [DllImport("gdiplus")] static extern int GdipGetFontHeight(IntPtr font, IntPtr graphics, float* height);
        [DllImport("gdiplus")] static extern int GdipGetFontHeightGivenDPI(IntPtr font, float dpi, float* height);
        [DllImport("gdiplus")] static extern int GdipGetLogFontW(IntPtr font, IntPtr graphics, byte* logfont);
        [DllImport("gdiplus")] static extern int GdipSetPageScale(IntPtr graphics, float scale);

        static int[] record;
        static int length;
        static void Begin(int size) { record = new int[size]; length = 0; }
        static void Put(int value) { if (length < record.Length) record[length++] = value; }
        // Through a stack slot: the compiler does not take a parameter's address (&value).
        static void PutFloat(float value)
        {
            float* slot = stackalloc float[1];
            *slot = value;
            Put(*(int*)slot);
        }
        // The record goes through a 32-bpp GDI bitmap and Canvas.Close's GetDIBits, so the runner
        // compares it value by value and reports the first that differ.
        static long Finish()
        {
            int* values = stackalloc int[length];
            for (int i = 0; i < length; i++) values[i] = record[i];
            Canvas.Width = length;
            Canvas.Height = 1;
            Canvas.Dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            Canvas.Bitmap = Gdi.CreateBitmap(length, 1, 1, 32, values);
            Canvas.Previous = Gdi.SelectObject(Canvas.Dc, Canvas.Bitmap);
            return Canvas.Close();
        }

        static IntPtr Family(string name)
        {
            IntPtr* slot = stackalloc IntPtr[1];
            slot[0] = IntPtr.Zero;
            fixed (char* text = name) Put(GdipCreateFontFamilyFromName(text, IntPtr.Zero, slot));
            return slot[0];
        }
        static void PutName(IntPtr family)
        {
            char* name = stackalloc char[32];
            for (int i = 0; i < 32; i++) name[i] = (char)0xffff;
            Put(GdipGetFamilyName(family, name, 0));
            for (int i = 0; i < 32; i++) Put(name[i]);
        }

        // Family lookup by name: case, substitutes, missing names; generic families; clones.
        public static long FamilyLookup()
        {
            Begin(2048);
            Start();
            string[] names = { "Segoe UI", "segoe ui", "SEGOE UI", "Microsoft Sans Serif", "Tahoma", "Arial", "Times New Roman",
                "Courier New", "MS Shell Dlg", "MS Shell Dlg 2" };
            for (int i = 0; i < names.Length; i++)
            {
                IntPtr family = Family(names[i]);
                if (family != IntPtr.Zero) { PutName(family); Put(GdipDeleteFontFamily(family)); }
            }
            IntPtr* slot = stackalloc IntPtr[1];
            Put(GdipCreateFontFamilyFromName(null, IntPtr.Zero, slot));
            for (int generic = 0; generic < 3; generic++)
            {
                slot[0] = IntPtr.Zero;
                Put(generic == 0 ? GdipGetGenericFontFamilySansSerif(slot) : generic == 1 ? GdipGetGenericFontFamilySerif(slot) : GdipGetGenericFontFamilyMonospace(slot));
                PutName(slot[0]);
                IntPtr first = slot[0];
                if (generic == 0) GdipGetGenericFontFamilySansSerif(slot);
                else if (generic == 1) GdipGetGenericFontFamilySerif(slot);
                else GdipGetGenericFontFamilyMonospace(slot);
                Put(first == slot[0] ? 1 : 0);
                Put(GdipDeleteFontFamily(first));
            }
            IntPtr segoe = Family("Segoe UI");
            IntPtr* clone = stackalloc IntPtr[1];
            Put(GdipCloneFontFamily(segoe, clone));
            Put(clone[0] == segoe ? 1 : 0);
            PutName(clone[0]);
            Put(GdipDeleteFontFamily(clone[0]));
            Put(GdipDeleteFontFamily(segoe));
            char* buffer = stackalloc char[32];
            Put(GdipGetFamilyName(IntPtr.Zero, buffer, 0));
            Stop();
            return Finish();
        }

        // Design metrics per face and style, including style values beyond bold and italic.
        public static long FamilyMetrics()
        {
            Begin(2048);
            Start();
            string[] names = { "Segoe UI", "Microsoft Sans Serif", "Tahoma", "Arial", "Times New Roman", "Courier New" };
            short* value = stackalloc short[1];
            int* available = stackalloc int[1];
            for (int i = 0; i < names.Length; i++)
            {
                IntPtr family = Family(names[i]);
                int[] styles = { 0, 1, 2, 3, 4, 8, 15, 16, -1 };
                for (int s = 0; s < styles.Length; s++)
                {
                    *available = -7;
                    Put(GdipIsStyleAvailable(family, styles[s], available)); Put(*available);
                    *value = -7; Put(GdipGetEmHeight(family, styles[s], value)); Put(*value);
                    *value = -7; Put(GdipGetCellAscent(family, styles[s], value)); Put(*value);
                    *value = -7; Put(GdipGetCellDescent(family, styles[s], value)); Put(*value);
                    *value = -7; Put(GdipGetLineSpacing(family, styles[s], value)); Put(*value);
                }
                GdipDeleteFontFamily(family);
            }
            Stop();
            return Finish();
        }

        static void PutFont(IntPtr font)
        {
            float* size = stackalloc float[1];
            int* value = stackalloc int[1];
            *size = -7; Put(GdipGetFontSize(font, size)); PutFloat(*size);
            *value = -7; Put(GdipGetFontUnit(font, value)); Put(*value);
            *value = -7; Put(GdipGetFontStyle(font, value)); Put(*value);
            IntPtr* family = stackalloc IntPtr[1];
            Put(GdipGetFamily(font, family));
            PutName(family[0]);
            GdipDeleteFontFamily(family[0]);
        }

        // GdipCreateFont across units, sizes and styles, and the font's reported values.
        public static long CreateFonts()
        {
            Begin(8192);
            Start();
            IntPtr family = Family("Segoe UI");
            IntPtr* font = stackalloc IntPtr[1];
            float[] sizes = { 9f, 8.25f, 12f, 0.5f, 0f, -3f, 1e6f };
            for (int unit = 0; unit <= 7; unit++)
                for (int s = 0; s < sizes.Length; s++)
                {
                    font[0] = IntPtr.Zero;
                    Put(GdipCreateFont(family, sizes[s], 0, unit, font));
                    if (font[0] != IntPtr.Zero) { PutFont(font[0]); Put(GdipDeleteFont(font[0])); }
                }
            int[] styles = { 1, 2, 3, 4, 8, 15, 16, -1 };
            for (int s = 0; s < styles.Length; s++)
            {
                font[0] = IntPtr.Zero;
                Put(GdipCreateFont(family, 9, styles[s], 3, font));
                if (font[0] != IntPtr.Zero) { PutFont(font[0]); Put(GdipDeleteFont(font[0])); }
            }
            Put(GdipCreateFont(IntPtr.Zero, 9, 0, 3, font));
            GdipCreateFont(family, 9, 1, 3, font);
            IntPtr* clone = stackalloc IntPtr[1];
            Put(GdipCloneFont(font[0], clone));
            Put(clone[0] == font[0] ? 1 : 0);
            PutFont(clone[0]);
            Put(GdipDeleteFont(clone[0]));
            Put(GdipDeleteFont(font[0]));
            // The family handle the font reports, twice: the same handle or a new one each time.
            GdipCreateFont(family, 9, 0, 3, font);
            IntPtr* a = stackalloc IntPtr[1];
            IntPtr* b = stackalloc IntPtr[1];
            GdipGetFamily(font[0], a);
            GdipGetFamily(font[0], b);
            Put(a[0] == b[0] ? 1 : 0);
            Put(a[0] == family ? 1 : 0);
            GdipDeleteFont(font[0]);
            GdipDeleteFontFamily(family);
            Stop();
            return Finish();
        }

        // Font heights through a Graphics (page units and scales) and given a DPI.
        public static long FontHeights()
        {
            Begin(4096);
            Start();
            IntPtr family = Family("Segoe UI");
            IntPtr dc = Canvas.Open(4, 4);
            IntPtr* graphics = stackalloc IntPtr[1];
            GdipCreateFromHDC(dc, graphics);
            IntPtr* font = stackalloc IntPtr[1];
            float* height = stackalloc float[1];
            float[] sizes = { 9f, 8.25f, 12f, 11f, 7.5f, 10f, 14.25f, 20f, 9.75f };
            int[] units = { 0, 2, 3, 4, 5, 6 };
            int[] pageUnits = { 1, 2, 3, 4, 5, 6 };
            for (int u = 0; u < units.Length; u++)
                for (int s = 0; s < sizes.Length; s++)
                {
                    GdipCreateFont(family, sizes[s], 0, units[u], font);
                    for (int p = 0; p < pageUnits.Length; p++)
                    {
                        GdipSetPageUnit(graphics[0], pageUnits[p]);
                        GdipSetPageScale(graphics[0], p >= 4 ? 2.5f : p == 1 ? 1.5f : 1f);
                        *height = -7; Put(GdipGetFontHeight(font[0], graphics[0], height)); PutFloat(*height);
                    }
                    float[] dpis = { 96f, 120f, 144f, 72f, 0f, 192f, 110.5f, 288f };
                    for (int d = 0; d < dpis.Length; d++) { *height = -7; Put(GdipGetFontHeightGivenDPI(font[0], dpis[d], height)); PutFloat(*height); }
                    GdipDeleteFont(font[0]);
                }
            string[] faces = { "Microsoft Sans Serif", "Tahoma", "Arial" };
            for (int f = 0; f < faces.Length; f++)
            {
                IntPtr other = Family(faces[f]);
                GdipCreateFont(other, 8.25f, 0, 3, font);
                GdipSetPageUnit(graphics[0], 1);
                GdipSetPageScale(graphics[0], 1f);
                Put(GdipGetFontHeight(font[0], graphics[0], height)); PutFloat(*height);
                Put(GdipGetFontHeightGivenDPI(font[0], 96, height)); PutFloat(*height);
                GdipDeleteFont(font[0]);
                GdipDeleteFontFamily(other);
            }
            GdipDeleteGraphics(graphics[0]);
            Canvas.Close();
            GdipDeleteFontFamily(family);
            Stop();
            return Finish();
        }

        static void PutLogFont(IntPtr font, IntPtr graphics)
        {
            byte* lf = stackalloc byte[92];
            for (int i = 0; i < 92; i++) lf[i] = 0xcd;
            Put(GdipGetLogFontW(font, graphics, lf));
            for (int i = 0; i < 92; i += 4) Put(*(int*)(lf + i));
        }

        // GdipGetLogFontW for fonts in each unit, size and style, through Graphics of each page unit.
        public static long LogFonts()
        {
            Begin(8192);
            Start();
            IntPtr family = Family("Segoe UI");
            IntPtr dc = Canvas.Open(4, 4);
            IntPtr* graphics = stackalloc IntPtr[1];
            GdipCreateFromHDC(dc, graphics);
            IntPtr* font = stackalloc IntPtr[1];
            float[] sizes = { 9f, 8.25f, 12f, 11.5f };
            int[] units = { 0, 2, 3, 4 };
            for (int u = 0; u < units.Length; u++)
                for (int s = 0; s < sizes.Length; s++)
                {
                    GdipCreateFont(family, sizes[s], 0, units[u], font);
                    GdipSetPageUnit(graphics[0], 1);
                    PutLogFont(font[0], graphics[0]);
                    GdipSetPageUnit(graphics[0], 3);
                    PutLogFont(font[0], graphics[0]);
                    GdipDeleteFont(font[0]);
                }
            GdipSetPageUnit(graphics[0], 1);
            for (int style = 1; style <= 15; style++)
            {
                GdipCreateFont(family, 9, style, 3, font);
                PutLogFont(font[0], graphics[0]);
                GdipDeleteFont(font[0]);
            }
            string[] faces = { "Microsoft Sans Serif", "Tahoma", "Courier New" };
            for (int f = 0; f < faces.Length; f++)
            {
                IntPtr other = Family(faces[f]);
                GdipCreateFont(other, 8.25f, 0, 3, font);
                PutLogFont(font[0], graphics[0]);
                GdipDeleteFont(font[0]);
                GdipDeleteFontFamily(other);
            }
            GdipDeleteGraphics(graphics[0]);
            Canvas.Close();
            GdipDeleteFontFamily(family);
            Stop();
            return Finish();
        }

        // Names Windows lacks fail with FontFamilyNotFound; the host cannot tell them from installed
        // faces outside its snapshot and reports a named error instead (decision 0149).
        public static long MissingFamily()
        {
            Begin(16);
            Start();
            Family("Nonexistent Family");
            Stop();
            return Finish();
        }

        // Windows' font mapper picks a fallback face (Arial here) for an unknown LOGFONT face; the
        // host reports a named error.
        public static long LogFontUnknownFace()
        {
            Begin(256);
            Start();
            byte* lf = stackalloc byte[92];
            IntPtr* font = stackalloc IntPtr[1];
            SetLogFont(lf, -11, 400, 0, 0, 0, "Nonexistent Family");
            Put(GdipCreateFontFromLogfontW(Gdi.CreateCompatibleDC(IntPtr.Zero), lf, font));
            PutFont(font[0]);
            Stop();
            return Finish();
        }

        // Positive and zero lfHeight go through GDI's cell-height mapping (12 -> 9, 15 -> 12 and
        // 0 -> 18 for Segoe UI); the host reports a named error.
        public static long LogFontCellHeight()
        {
            Begin(256);
            Start();
            byte* lf = stackalloc byte[92];
            IntPtr* font = stackalloc IntPtr[1];
            SetLogFont(lf, 12, 400, 0, 0, 0, "Segoe UI");
            Put(GdipCreateFontFromLogfontW(Gdi.CreateCompatibleDC(IntPtr.Zero), lf, font));
            PutFont(font[0]);
            Stop();
            return Finish();
        }

        static void SetLogFont(byte* lf, int height, int weight, int italic, int underline, int strike, string face)
        {
            for (int i = 0; i < 92; i++) lf[i] = 0;
            *(int*)lf = height;
            *(int*)(lf + 16) = weight;
            lf[20] = (byte)italic; lf[21] = (byte)underline; lf[22] = (byte)strike;
            lf[23] = 1;
            for (int i = 0; i < face.Length && i < 31; i++) ((char*)(lf + 28))[i] = face[i];
        }

        // GdipCreateFontFromLogfontW on a memory DC: heights, weights, flags and face names, and
        // the round trip through GdipGetLogFontW.
        public static long FontsFromLogFonts()
        {
            Begin(8192);
            Start();
            IntPtr dc = Canvas.Open(4, 4);
            IntPtr* graphics = stackalloc IntPtr[1];
            GdipCreateFromHDC(dc, graphics);
            IntPtr* font = stackalloc IntPtr[1];
            byte* lf = stackalloc byte[92];
            int[] heights = { -12, -11, -16, -9, -13, -1, -200 };
            for (int h = 0; h < heights.Length; h++)
            {
                SetLogFont(lf, heights[h], 400, 0, 0, 0, "Segoe UI");
                font[0] = IntPtr.Zero;
                Put(GdipCreateFontFromLogfontW(dc, lf, font));
                if (font[0] != IntPtr.Zero) { PutFont(font[0]); PutLogFont(font[0], graphics[0]); GdipDeleteFont(font[0]); }
            }
            int[] weights = { 0, 100, 300, 500, 550, 600, 700, 800, 900, 1000 };
            for (int w = 0; w < weights.Length; w++)
            {
                SetLogFont(lf, -12, weights[w], 0, 0, 0, "Segoe UI");
                font[0] = IntPtr.Zero;
                Put(GdipCreateFontFromLogfontW(dc, lf, font));
                if (font[0] != IntPtr.Zero) { PutFont(font[0]); GdipDeleteFont(font[0]); }
            }
            for (int flags = 1; flags < 8; flags++)
            {
                SetLogFont(lf, -12, 400, flags & 1, (flags >> 1) & 1, (flags >> 2) & 1, "Segoe UI");
                Put(GdipCreateFontFromLogfontW(dc, lf, font));
                PutFont(font[0]);
                PutLogFont(font[0], graphics[0]);
                GdipDeleteFont(font[0]);
            }
            string[] faces = { "MS Shell Dlg", "MS Shell Dlg 2", "Microsoft Sans Serif", "Tahoma", "segoe ui", "" };
            for (int f = 0; f < faces.Length; f++)
            {
                SetLogFont(lf, -11, 400, 0, 0, 0, faces[f]);
                font[0] = IntPtr.Zero;
                Put(GdipCreateFontFromLogfontW(dc, lf, font));
                if (font[0] != IntPtr.Zero) { PutFont(font[0]); PutLogFont(font[0], graphics[0]); GdipDeleteFont(font[0]); }
            }
            SetLogFont(lf, -12, 400, 0, 0, 0, "Segoe UI");
            Put(GdipCreateFontFromLogfontW(dc, null, font));
            GdipDeleteGraphics(graphics[0]);
            Canvas.Close();
            Stop();
            return Finish();
        }
    }
}
