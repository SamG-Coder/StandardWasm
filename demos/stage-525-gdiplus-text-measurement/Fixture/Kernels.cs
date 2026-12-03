using System;
using System.Runtime.InteropServices;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 525 (lane D of #329, decision 0205): GDI+ string formats and MeasureString, as
    // System.Drawing's Graphics.MeasureString and WinForms' autoscaling call them. Each kernel
    // records what GDI+ reports, and returns its hash. Graphics come from memory DCs only.
    public static unsafe class Kernels
    {
        [DllImport("gdiplus")] static extern int GdipCreateFontFamilyFromName(char* name, IntPtr collection, IntPtr* family);
        [DllImport("gdiplus")] static extern int GdipDeleteFontFamily(IntPtr family);
        [DllImport("gdiplus")] static extern int GdipCreateFont(IntPtr family, float size, int style, int unit, IntPtr* font);
        [DllImport("gdiplus")] static extern int GdipDeleteFont(IntPtr font);
        [DllImport("gdiplus")] static extern int GdipCreateStringFormat(int flags, int language, IntPtr* format);
        [DllImport("gdiplus")] static extern int GdipStringFormatGetGenericDefault(IntPtr* format);
        [DllImport("gdiplus")] static extern int GdipStringFormatGetGenericTypographic(IntPtr* format);
        [DllImport("gdiplus")] static extern int GdipCloneStringFormat(IntPtr format, IntPtr* clone);
        [DllImport("gdiplus")] static extern int GdipDeleteStringFormat(IntPtr format);
        [DllImport("gdiplus")] static extern int GdipSetStringFormatFlags(IntPtr format, int flags);
        [DllImport("gdiplus")] static extern int GdipGetStringFormatFlags(IntPtr format, int* flags);
        [DllImport("gdiplus")] static extern int GdipSetStringFormatAlign(IntPtr format, int align);
        [DllImport("gdiplus")] static extern int GdipGetStringFormatAlign(IntPtr format, int* align);
        [DllImport("gdiplus")] static extern int GdipSetStringFormatLineAlign(IntPtr format, int align);
        [DllImport("gdiplus")] static extern int GdipGetStringFormatLineAlign(IntPtr format, int* align);
        [DllImport("gdiplus")] static extern int GdipSetStringFormatTrimming(IntPtr format, int trimming);
        [DllImport("gdiplus")] static extern int GdipGetStringFormatTrimming(IntPtr format, int* trimming);
        [DllImport("gdiplus")] static extern int GdipSetStringFormatHotkeyPrefix(IntPtr format, int prefix);
        [DllImport("gdiplus")] static extern int GdipGetStringFormatHotkeyPrefix(IntPtr format, int* prefix);
        [DllImport("gdiplus")] static extern int GdipMeasureString(IntPtr graphics, char* text, int length, IntPtr font, float* layout,
            IntPtr format, float* box, int* fitted, int* lines);
        [DllImport("gdiplus")] static extern int GdipDrawString(IntPtr graphics, char* text, int length, IntPtr font, float* layout,
            IntPtr format, IntPtr brush);

        static int[] record;
        static int length;
        static void Begin(int size) { record = new int[size]; length = 0; }
        static void Put(int value) { if (length < record.Length) record[length++] = value; }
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
        static IntPtr Graphics()
        {
            IntPtr dc = Canvas.Open(4, 4);
            IntPtr* slot = stackalloc IntPtr[1];
            GdipCreateFromHDC(dc, slot);
            return slot[0];
        }
        static void Close(IntPtr graphics)
        {
            GdipDeleteGraphics(graphics);
            Canvas.Close();
        }

        // Measures text (the whole string when count is -2, else count characters, -1 meaning
        // null-terminated) in a layout rectangle and records the status, box, fitted code points and
        // lines.
        static void Measure(IntPtr graphics, string text, int count, IntPtr font, float x, float y, float width, float height, IntPtr format)
        {
            float* layout = stackalloc float[4];
            layout[0] = x; layout[1] = y; layout[2] = width; layout[3] = height;
            float* box = stackalloc float[4];
            for (int i = 0; i < 4; i++) box[i] = -7;
            int* fitted = stackalloc int[1];
            int* lines = stackalloc int[1];
            *fitted = -7; *lines = -7;
            int status;
            fixed (char* chars = text) status = GdipMeasureString(graphics, chars, count == -2 ? text.Length : count, font, layout, format, box, fitted, lines);
            Put(status);
            for (int i = 0; i < 4; i++) PutFloat(box[i]);
            Put(*fitted); Put(*lines);
        }

        static readonly string[] Texts = { "Hello, World!", "H", "iiii", "AV Wa", "  lead", "trail  ", " ", "a  b c", "OK", "Cancel",
            "The quick brown fox jumps over the lazy dog 0123456789", "WWWWWWWWWWWWWWWWWWWWWWWWWWWW", "Àéñüß Œš –— ‘’ “” … €™",
            "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~" };

        // String formats: created, generic and cloned; their flags, alignments, trimming and
        // hotkey prefix; the generic objects are shared.
        public static long StringFormats()
        {
            Begin(1024);
            Put(Start());
            IntPtr* slot = stackalloc IntPtr[1];
            IntPtr* other = stackalloc IntPtr[1];
            int* value = stackalloc int[1];
            int[] flags = { 0, 0x1000, 0x800, 0x4000 | 0x2000, 0x7fff };
            for (int i = 0; i < flags.Length; i++)
            {
                slot[0] = IntPtr.Zero;
                Put(GdipCreateStringFormat(flags[i], 0, slot));
                *value = -7; Put(GdipGetStringFormatFlags(slot[0], value)); Put(*value);
                *value = -7; Put(GdipGetStringFormatAlign(slot[0], value)); Put(*value);
                *value = -7; Put(GdipGetStringFormatLineAlign(slot[0], value)); Put(*value);
                *value = -7; Put(GdipGetStringFormatTrimming(slot[0], value)); Put(*value);
                *value = -7; Put(GdipGetStringFormatHotkeyPrefix(slot[0], value)); Put(*value);
                Put(GdipDeleteStringFormat(slot[0]));
            }
            for (int generic = 0; generic < 2; generic++)
            {
                Put(generic == 0 ? GdipStringFormatGetGenericDefault(slot) : GdipStringFormatGetGenericTypographic(slot));
                Put(generic == 0 ? GdipStringFormatGetGenericDefault(other) : GdipStringFormatGetGenericTypographic(other));
                Put(slot[0] == other[0] ? 1 : 0);
                *value = -7; Put(GdipGetStringFormatFlags(slot[0], value)); Put(*value);
                *value = -7; Put(GdipGetStringFormatAlign(slot[0], value)); Put(*value);
                *value = -7; Put(GdipGetStringFormatLineAlign(slot[0], value)); Put(*value);
                *value = -7; Put(GdipGetStringFormatTrimming(slot[0], value)); Put(*value);
                *value = -7; Put(GdipGetStringFormatHotkeyPrefix(slot[0], value)); Put(*value);
                Put(GdipCloneStringFormat(slot[0], other));
                Put(slot[0] == other[0] ? 1 : 0);
                *value = -7; Put(GdipGetStringFormatFlags(other[0], value)); Put(*value);
                *value = -7; Put(GdipGetStringFormatTrimming(other[0], value)); Put(*value);
                Put(GdipDeleteStringFormat(other[0]));
                // Deleting a generic format leaves it usable.
                Put(GdipDeleteStringFormat(slot[0]));
                *value = -7; Put(GdipGetStringFormatFlags(slot[0], value)); Put(*value);
            }
            // Setters and getters on a created format, including out-of-range values.
            GdipCreateStringFormat(0, 0, slot);
            int[] values = { 0, 1, 2, 3, -1 };
            for (int i = 0; i < values.Length; i++)
            {
                Put(GdipSetStringFormatAlign(slot[0], values[i])); *value = -7; GdipGetStringFormatAlign(slot[0], value); Put(*value);
                Put(GdipSetStringFormatLineAlign(slot[0], values[i])); *value = -7; GdipGetStringFormatLineAlign(slot[0], value); Put(*value);
                Put(GdipSetStringFormatHotkeyPrefix(slot[0], values[i])); *value = -7; GdipGetStringFormatHotkeyPrefix(slot[0], value); Put(*value);
            }
            int[] trimmings = { 0, 1, 2, 3, 4, 5, 6, -1 };
            for (int i = 0; i < trimmings.Length; i++) { Put(GdipSetStringFormatTrimming(slot[0], trimmings[i])); *value = -7; GdipGetStringFormatTrimming(slot[0], value); Put(*value); }
            Put(GdipSetStringFormatFlags(slot[0], 0x4800)); *value = -7; GdipGetStringFormatFlags(slot[0], value); Put(*value);
            Put(GdipDeleteStringFormat(slot[0]));
            Put(GdipCreateStringFormat(0, 0, null));
            Put(GdipGetStringFormatFlags(IntPtr.Zero, value));
            Put(GdipDeleteStringFormat(IntPtr.Zero));
            Stop();
            return Finish();
        }

        // GenericTypographic MeasureString: every face of the snapshot, each style, several sizes.
        public static long TypographicMeasure()
        {
            Begin(16384);
            Put(Start());
            IntPtr graphics = Graphics();
            IntPtr* slot = stackalloc IntPtr[1];
            GdipStringFormatGetGenericTypographic(slot);
            IntPtr typographic = slot[0];
            GdipCloneStringFormat(typographic, slot);
            IntPtr trailing = slot[0];
            GdipSetStringFormatFlags(trailing, 0x6000 | 0x800);
            string[] faces = { "Segoe UI", "Microsoft Sans Serif", "Tahoma", "Arial", "Times New Roman", "Courier New" };
            float[] sizes = { 12f, 13.333333f, 11f, 16.5f };
            for (int f = 0; f < faces.Length; f++)
            {
                IntPtr family = Family(faces[f]);
                for (int style = 0; style < 4; style++)
                    for (int s = 0; s < sizes.Length; s++)
                    {
                        IntPtr font = Font(family, sizes[s], style, 2);
                        for (int t = 0; t < Texts.Length; t++)
                        {
                            Measure(graphics, Texts[t], -2, font, 0, 0, 0, 0, typographic);
                            if (t < 8) Measure(graphics, Texts[t], -2, font, 3.5f, -7.25f, 0, 0, trailing);
                        }
                        GdipDeleteFont(font);
                    }
                GdipDeleteFontFamily(family);
            }
            GdipDeleteStringFormat(trailing);
            Close(graphics);
            Stop();
            return Finish();
        }

        // The default format (null, GenericDefault and a created one): padding, tracking and the
        // extra line height; trailing spaces; every hint.
        public static long DefaultMeasure()
        {
            Begin(16384);
            Put(Start());
            IntPtr graphics = Graphics();
            IntPtr* slot = stackalloc IntPtr[1];
            GdipStringFormatGetGenericDefault(slot);
            IntPtr generic = slot[0];
            GdipCreateStringFormat(0x800, 0, slot);
            IntPtr trailing = slot[0];
            GdipCreateStringFormat(0x4000 | 0x2000 | 0x4, 0, slot);   // GenericTypographic's flags, not its layout
            IntPtr lookalike = slot[0];
            string[] faces = { "Segoe UI", "Microsoft Sans Serif", "Tahoma", "Arial", "Times New Roman", "Courier New" };
            float[] sizes = { 12f, 13.333333f, 9.5f, 20.25f };
            for (int f = 0; f < faces.Length; f++)
            {
                IntPtr family = Family(faces[f]);
                for (int style = 0; style < 4; style++)
                    for (int s = 0; s < sizes.Length; s++)
                    {
                        IntPtr font = Font(family, sizes[s], style, 2);
                        for (int t = 0; t < Texts.Length; t++)
                        {
                            Measure(graphics, Texts[t], -2, font, 0, 0, 0, 0, IntPtr.Zero);
                            if (f == 0 || t < 3) Measure(graphics, Texts[t], -2, font, 10.5f, 2.25f, 0, 0, trailing);
                            if (f == 0 && style == 0) { Measure(graphics, Texts[t], -2, font, 0, 0, 0, 0, generic); Measure(graphics, Texts[t], -2, font, 0, 0, 0, 0, lookalike); }
                        }
                        GdipDeleteFont(font);
                    }
                GdipDeleteFontFamily(family);
            }
            IntPtr segoe = Family("Segoe UI");
            IntPtr nine = Font(segoe, 12, 0, 2);
            for (int hint = 0; hint <= 5; hint++)
            {
                GdipSetTextRenderingHint(graphics, hint);
                Measure(graphics, Texts[0], -2, nine, 0, 0, 0, 0, IntPtr.Zero);
                Measure(graphics, Texts[10], -2, nine, 0, 0, 0, 0, trailing);
            }
            GdipDeleteFont(nine);
            GdipDeleteFontFamily(segoe);
            GdipDeleteStringFormat(trailing);
            GdipDeleteStringFormat(lookalike);
            Close(graphics);
            Stop();
            return Finish();
        }

        // Fonts in points (WinForms' default 8.25 pt and 9 pt) and other units, through Display
        // and Pixel page units.
        public static long FontUnits()
        {
            Begin(4096);
            Put(Start());
            IntPtr graphics = Graphics();
            IntPtr* slot = stackalloc IntPtr[1];
            GdipStringFormatGetGenericTypographic(slot);
            IntPtr typographic = slot[0];
            IntPtr family = Family("Segoe UI");
            IntPtr sans = Family("Microsoft Sans Serif");
            float[] sizes = { 8.25f, 9f, 10f, 12f, 7.5f };
            int[] units = { 3, 0, 2, 4, 5, 6 };
            for (int page = 1; page <= 2; page++)
            {
                GdipSetPageUnit(graphics, page);
                for (int u = 0; u < units.Length; u++)
                    for (int s = 0; s < sizes.Length; s++)
                    {
                        float size = units[u] == 4 ? sizes[s] / 72 : units[u] == 6 ? sizes[s] / 3 : sizes[s];
                        IntPtr font = Font(u == 0 ? sans : family, size, 0, units[u]);
                        Measure(graphics, Texts[0], -2, font, 0, 0, 0, 0, IntPtr.Zero);
                        Measure(graphics, Texts[9], -2, font, 0, 0, 0, 0, typographic);
                        GdipDeleteFont(font);
                    }
            }
            GdipDeleteFontFamily(family);
            GdipDeleteFontFamily(sans);
            Close(graphics);
            Stop();
            return Finish();
        }

        // The layout rectangle: alignment and line alignment in a wide rectangle and at a point,
        // a rectangle as tall or shorter than the line, and a rectangle wider than the text.
        public static long LayoutRectangles()
        {
            Begin(4096);
            Put(Start());
            IntPtr graphics = Graphics();
            IntPtr* slot = stackalloc IntPtr[1];
            IntPtr family = Family("Segoe UI");
            IntPtr font = Font(family, 12, 0, 2);
            for (int typographic = 0; typographic < 2; typographic++)
                for (int align = 0; align < 3; align++)
                    for (int line = 0; line < 3; line++)
                    {
                        if (typographic == 0) GdipCreateStringFormat(0, 0, slot);
                        else { IntPtr* generic = stackalloc IntPtr[1]; GdipStringFormatGetGenericTypographic(generic); GdipCloneStringFormat(generic[0], slot); }
                        GdipSetStringFormatAlign(slot[0], align);
                        GdipSetStringFormatLineAlign(slot[0], line);
                        Measure(graphics, "Cancel", -2, font, 5, 6, 0, 0, slot[0]);
                        Measure(graphics, "Cancel", -2, font, 5, 6, 200, 0, slot[0]);
                        Measure(graphics, "Cancel", -2, font, 5, 6, 0, 40, slot[0]);
                        Measure(graphics, "Cancel", -2, font, 5, 6, 200.5f, 40.25f, slot[0]);
                        GdipDeleteStringFormat(slot[0]);
                    }
            GdipDeleteFont(font);
            GdipDeleteFontFamily(family);
            Close(graphics);
            Stop();
            return Finish();
        }

        // Lengths, empty and null text, and null arguments.
        public static long Arguments()
        {
            Begin(1024);
            Put(Start());
            IntPtr graphics = Graphics();
            IntPtr family = Family("Segoe UI");
            IntPtr font = Font(family, 12, 0, 2);
            Measure(graphics, "Hello, World!", -1, font, 0, 0, 0, 0, IntPtr.Zero);
            Measure(graphics, "Hello, World!", 5, font, 0, 0, 0, 0, IntPtr.Zero);
            Measure(graphics, "Hello, World!", 0, font, 0, 0, 0, 0, IntPtr.Zero);
            Measure(graphics, "", -2, font, 0, 0, 0, 0, IntPtr.Zero);
            Measure(graphics, "x", -2, IntPtr.Zero, 0, 0, 0, 0, IntPtr.Zero);
            Measure(IntPtr.Zero, "x", -2, font, 0, 0, 0, 0, IntPtr.Zero);
            float* layout = stackalloc float[4];
            layout[0] = layout[1] = layout[2] = layout[3] = 0;
            float* box = stackalloc float[4];
            fixed (char* text = "x")
            {
                Put(GdipMeasureString(graphics, null, 1, font, layout, IntPtr.Zero, box, null, null));
                Put(GdipMeasureString(graphics, text, 1, font, null, IntPtr.Zero, box, null, null));
                Put(GdipMeasureString(graphics, text, 1, font, layout, IntPtr.Zero, null, null, null));
                Put(GdipMeasureString(graphics, text, 1, font, layout, IntPtr.Zero, box, null, null));
                PutFloat(box[2]);
            }
            GdipDeleteFont(font);
            GdipDeleteFontFamily(family);
            Close(graphics);
            Stop();
            return Finish();
        }

        // DrawString: not implemented by the browser host yet (decision 0205), so it reports a
        // named error there; Windows draws.
        public static long DrawText()
        {
            Begin(16);
            Put(Start());
            IntPtr graphics = Graphics();
            IntPtr family = Family("Segoe UI");
            IntPtr font = Font(family, 12, 0, 2);
            IntPtr* brush = stackalloc IntPtr[1];
            GdipCreateSolidFill(unchecked((int)0xff000000), brush);
            float* layout = stackalloc float[4];
            layout[0] = layout[1] = layout[2] = layout[3] = 0;
            fixed (char* text = "x") Put(GdipDrawString(graphics, text, 1, font, layout, IntPtr.Zero, brush[0]));
            GdipDeleteBrush(brush[0]);
            GdipDeleteFont(font);
            GdipDeleteFontFamily(family);
            Close(graphics);
            Stop();
            return Finish();
        }
    }
}
