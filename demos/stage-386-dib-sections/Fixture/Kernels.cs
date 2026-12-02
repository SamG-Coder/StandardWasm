using System;
using System.Runtime.InteropServices;

namespace GdiFixture
{
    public static unsafe class Dib
    {
        [DllImport("gdi32")] public static extern IntPtr CreateDIBSection(IntPtr dc, BitmapInfoHeader* info, int usage, void** bits, IntPtr section, int offset);
        [DllImport("gdi32")] public static extern int GdiFlush();
        [DllImport("gdi32")] public static extern int GetNearestColor(IntPtr dc, int color);
        [DllImport("gdi32")] public static extern int GetDIBits(IntPtr dc, IntPtr bitmap, int start, int lines, void* bits, int* info, int usage);
        [DllImport("gdi32")] public static extern int TextOutW(IntPtr dc, int x, int y, ushort* text, int count);
    }

    // Stage 386 (issue #329, lane D): DIB sections, the GetDIBits format query and GetNearestColor,
    // as WinForms' BufferedGraphicsContext uses them. Each kernel works on memory DCs only (no
    // window is shown) and returns a hash of what it observes. Pointer values differ between
    // Windows and the browser, so kernels compare pointers with each other but never mix them in.
    public static unsafe class Kernels
    {
        const int Whiteness = 0x00FF0062, Srccopy = 0x00CC0020;

        static long Mix(long hash, long value) => unchecked(hash * 1000003 + value);

        // A 32-bpp DIB header with optional BI_BITFIELDS masks after it.
        static IntPtr Create(int width, int height, int compression, void** bits)
        {
            int* header = stackalloc int[13];
            for (int i = 0; i < 13; i++) header[i] = 0;
            header[0] = 40; header[1] = width; header[2] = height; header[3] = 1 | (32 << 16); header[4] = compression;
            if (compression == 3) { header[10] = 0xFF0000; header[11] = 0xFF00; header[12] = 0xFF; }
            return Dib.CreateDIBSection(IntPtr.Zero, (BitmapInfoHeader*)header, 0, bits, IntPtr.Zero, 0);
        }

        static long MixMemory(long hash, int* pixels, int count)
        {
            for (int i = 0; i < count; i++) hash = Mix(hash, (uint)pixels[i]);
            return hash;
        }

        // Top-down and bottom-up sections in BI_RGB and BI_BITFIELDS: GDI drawing appears in the
        // memory at *ppvBits in the right rows, and direct writes are what GDI then reads.
        public static long SectionsAndMemory()
        {
            long result = 0;
            int[] heights = { -3, 3 }, compressions = { 0, 3 };
            foreach (int height in heights)
                foreach (int compression in compressions)
                {
                    void* bits;
                    IntPtr bitmap = Create(4, height, compression, &bits);
                    result = Mix(result, bitmap == IntPtr.Zero ? 0 : 1);
                    IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
                    IntPtr previous = Gdi.SelectObject(dc, bitmap);
                    result = Mix(result, Gdi.PatBlt(dc, 0, 0, 4, 3, Whiteness));
                    result = Mix(result, Gdi.SetPixel(dc, 1, 0, 0x0000FF));
                    IntPtr brush = Gdi.CreateSolidBrush(0x00336699);
                    Rect rect = new Rect { Left = 2, Top = 1, Right = 4, Bottom = 3 };
                    result = Mix(result, Gdi.FillRect(dc, &rect, brush));
                    Gdi.DeleteObject(brush);
                    result = Mix(result, Dib.GdiFlush());
                    result = MixMemory(result, (int*)bits, 12);
                    ((int*)bits)[2] = 0x00123456;
                    ((int*)bits)[11] = 0x7F654321;
                    result = Mix(result, Gdi.GetPixel(dc, 2, 0));
                    result = Mix(result, Gdi.GetPixel(dc, 2, 2));
                    result = Mix(result, Gdi.GetPixel(dc, 3, 2));
                    result = Mix(result, Gdi.GetPixel(dc, 3, 0));
                    Gdi.SelectObject(dc, previous);
                    Gdi.DeleteDC(dc);
                    result = Mix(result, Gdi.DeleteObject(bitmap));
                }
            return result;
        }

        // GetObject on a DIB section: BITMAP (24 bytes, bmBits = the section's pixels) and
        // DIBSECTION (84 bytes on x86), with a zero-size query.
        public static long SectionObjects()
        {
            long result = 0;
            int[] heights = { -5, 5 }, compressions = { 0, 3 };
            byte* buffer = stackalloc byte[128];
            foreach (int height in heights)
                foreach (int compression in compressions)
                {
                    void* bits;
                    IntPtr bitmap = Create(6, height, compression, &bits);
                    result = Mix(result, Gdi.GetObjectType(bitmap));
                    result = Mix(result, Gdi.GetObject(bitmap, 0, null));
                    for (int i = 0; i < 128; i++) buffer[i] = 0xEE;
                    result = Mix(result, Gdi.GetObject(bitmap, 24, buffer));
                    int* words = (int*)buffer;
                    for (int i = 0; i < 5; i++) result = Mix(result, words[i]);
                    result = Mix(result, (IntPtr)words[5] == (IntPtr)bits ? 1 : 0);
                    result = Mix(result, words[6]);              // past the BITMAP: untouched
                    for (int i = 0; i < 128; i++) buffer[i] = 0xEE;
                    result = Mix(result, Gdi.GetObject(bitmap, 128, buffer));
                    for (int i = 6; i < 22; i++) result = Mix(result, words[i]);
                    result = Mix(result, (IntPtr)words[5] == (IntPtr)bits ? 1 : 0);
                    result = Mix(result, words[22]);
                    Gdi.DeleteObject(bitmap);
                    result = Mix(result, Gdi.GetObject(bitmap, 24, buffer));
                }
            return result;
        }

        // The format query WinForms' BufferedGraphicsContext makes: GetDIBits with no bits on a
        // 1x1 compatible bitmap, first with biBitCount 0 (header only), then again (color table).
        public static long FormatQuery()
        {
            long result = 0;
            int* info = stackalloc int[16];
            for (int pass = 0; pass < 2; pass++)
            {
                // pass 0: a DC holding a 32-bpp bitmap; pass 1: a new DC with its 1-bpp default bitmap.
                IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
                IntPtr selected = IntPtr.Zero, previous = IntPtr.Zero;
                if (pass == 0) { selected = Gdi.CreateBitmap(2, 2, 1, 32, null); previous = Gdi.SelectObject(dc, selected); }
                IntPtr compatible = Gdi.CreateCompatibleBitmap(dc, 1, 1);
                for (int i = 0; i < 16; i++) info[i] = 0x7777;
                info[0] = 40; info[3] = 0x7777 & 0xFFFF;           // biPlanes 0x7777, biBitCount 0
                result = Mix(result, Dib.GetDIBits(dc, compatible, 0, 0, null, info, 0));
                for (int i = 0; i < 13; i++) result = Mix(result, info[i]);
                result = Mix(result, Dib.GetDIBits(dc, compatible, 0, 0, null, info, 0));
                for (int i = 0; i < 13; i++) result = Mix(result, info[i]);
                Gdi.DeleteObject(compatible);
                if (pass == 0) { Gdi.SelectObject(dc, previous); Gdi.DeleteObject(selected); }
                Gdi.DeleteDC(dc);
            }
            return result;
        }

        // A DIB section as a BitBlt source and as a text target, read back through its memory.
        public static long BlitAndText()
        {
            void* bits;
            IntPtr section = Create(40, 16, 0, &bits);
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr previous = Gdi.SelectObject(dc, section);
            Gdi.PatBlt(dc, 0, 0, 40, 16, Whiteness);
            LogFont logFont = new LogFont { Height = -12, Weight = 400, CharSet = 1 };
            Faces.Write(&logFont, "Segoe UI");
            IntPtr font = Gdi.CreateFontIndirectW(&logFont);
            IntPtr oldFont = Gdi.SelectObject(dc, font);
            Gdi.SetBkMode(dc, 1);
            long result;
            fixed (char* text = "DIB") result = Dib.TextOutW(dc, 2, 1, (ushort*)text, 3);
            Gdi.SelectObject(dc, oldFont);
            Gdi.DeleteObject(font);
            result = MixMemory(result, (int*)bits, 40 * 16);
            IntPtr target = Canvas.Open(48, 20);
            result = Mix(result, Gdi.BitBlt(target, 4, 2, 40, 16, dc, 0, 0, Srccopy));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteDC(dc);
            Gdi.DeleteObject(section);
            return Mix(Canvas.Close(), result);
        }

        // GetNearestColor on a 32-bpp DIB DC: RGB unchanged, PALETTERGB flags dropped,
        // PALETTEINDEX through DEFAULT_PALETTE, and CLR_INVALID for a bad DC.
        public static long NearestColor()
        {
            void* bits;
            IntPtr section = Create(2, -2, 0, &bits);
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr previous = Gdi.SelectObject(dc, section);
            long result = 0;
            int[] colors = { 0x123456, 0x02123456, 0x01000005, 0x01000000, 0x0100000D, 0x00FFFFFF, 0x02000000 };
            foreach (int color in colors) result = Mix(result, Dib.GetNearestColor(dc, color));
            result = Mix(result, Dib.GetNearestColor((IntPtr)0x12345, 0x123456));
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteDC(dc);
            Gdi.DeleteObject(section);
            return result;
        }
    }
}
