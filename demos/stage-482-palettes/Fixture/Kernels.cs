using System;
using static GdiFixture.Palettes;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 482 (lane D2 of #329, decision 0141): GDI palettes on 32-bpp memory DCs and GDI+'s
    // halftone palette. Each kernel hashes return values and palette entries.
    public static unsafe class Kernels
    {
        const int DefaultPalette = 15, ObjPal = 5;

        static long Entries(IntPtr palette, int start, int count, long result)
        {
            int* entries = stackalloc int[300];
            for (int i = 0; i < 300; i++) entries[i] = 0x7e7e7e7e;
            int n = GetPaletteEntries(palette, start, count, entries);
            result = Mix(result, n);
            for (int i = 0; i < (n > 0 ? n : 0); i++) result = Mix(result, entries[i]);
            return result;
        }

        public static long DefaultPaletteEntries()
        {
            IntPtr palette = Gdi.GetStockObject(DefaultPalette);
            long result = Entries(palette, 0, 300, 0);
            result = Entries(palette, 5, 4, result);
            result = Entries(palette, 19, 5, result);
            result = Entries(palette, 20, 1, result);
            result = Mix(result, GetPaletteEntries(palette, 0, 0, null));
            short* count = stackalloc short[1];
            result = Mix(result, Gdi.GetObject(palette, 2, count));
            result = Mix(result, *count);
            result = Mix(result, Gdi.GetObjectType(palette));
            result = Mix(result, GetNearestPaletteIndex(palette, 0x00102030));
            result = Mix(result, GetNearestPaletteIndex(palette, 0x00c0c0c0));
            result = Mix(result, GetNearestPaletteIndex(palette, 0x00ffffff));
            result = Mix(result, GetNearestPaletteIndex(palette, 0x00808081));
            result = Mix(result, Gdi.DeleteObject(palette));                          // stock: kept
            return Mix(result, Gdi.GetObjectType(palette));
        }

        static IntPtr Create(int version, int count)
        {
            byte* logPalette = stackalloc byte[4 + 4 * 8];
            *(ushort*)logPalette = (ushort)version;
            *(ushort*)(logPalette + 2) = (ushort)count;
            for (int i = 0; i < 8; i++)
            {
                logPalette[4 + 4 * i] = (byte)(i * 50);
                logPalette[5 + 4 * i] = (byte)(255 - i * 40);
                logPalette[6 + 4 * i] = (byte)(i * 7);
                logPalette[7 + 4 * i] = (byte)(i == 2 ? 4 : i == 3 ? 1 : 0);
            }
            return CreatePalette(logPalette);
        }

        public static long CreatedPalettes()
        {
            IntPtr palette = Create(0x300, 5);
            long result = Mix(palette != IntPtr.Zero ? 1 : 0, Gdi.GetObjectType(palette));
            short* count = stackalloc short[1];
            result = Mix(result, Gdi.GetObject(palette, 2, count));
            result = Mix(result, *count);
            result = Entries(palette, 0, 10, result);
            result = Entries(palette, 1, 10, result);
            result = Entries(palette, 7, 2, result);
            result = Mix(result, GetPaletteEntries(palette, 0, 0, null));
            int* updates = stackalloc int[2];
            updates[0] = 0x04112233; updates[1] = 0x00445566;
            result = Mix(result, SetPaletteEntries(palette, 3, 5, updates));
            result = Entries(palette, 0, 5, result);
            result = Mix(result, GetNearestPaletteIndex(palette, 0x00334455));
            result = Mix(result, Create(0x200, 5) == IntPtr.Zero ? 1 : 0);
            result = Mix(result, Create(0x300, 0) == IntPtr.Zero ? 1 : 0);
            result = Mix(result, SetPaletteEntries(Gdi.GetStockObject(DefaultPalette), 0, 1, updates));
            result = Mix(result, Gdi.DeleteObject(palette));
            return result;
        }

        public static long SelectAndRealize()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr bitmap = Gdi.CreateBitmap(4, 4, 1, 32, null);
            IntPtr oldBitmap = Gdi.SelectObject(dc, bitmap);
            IntPtr palette = Create(0x300, 5);
            IntPtr stock = Gdi.GetStockObject(DefaultPalette);
            long result = Mix(SelectPalette(dc, palette, 0) == stock ? 1 : 0, Gdi.GetCurrentObject(dc, ObjPal) == palette ? 1 : 0);
            result = Mix(result, RealizePalette(dc));
            result = Mix(result, RealizePalette(dc));
            result = Mix(result, SelectPalette(dc, stock, 1) == palette ? 1 : 0);
            result = Mix(result, RealizePalette(dc));
            result = Mix(result, SelectPalette(dc, bitmap, 0) == IntPtr.Zero ? 1 : 0);    // not a palette
            result = Mix(result, SelectPalette(dc, IntPtr.Zero, 0) == IntPtr.Zero ? 1 : 0);
            SelectPalette(dc, palette, 0);
            result = Mix(result, Gdi.DeleteObject(palette));                              // selected: refused
            result = Mix(result, Gdi.GetObjectType(palette));
            int* entries = stackalloc int[256];
            result = Mix(result, GetSystemPaletteEntries(dc, 0, 256, entries));
            SelectPalette(dc, stock, 0);
            result = Mix(result, Gdi.DeleteObject(palette));                              // now deleted
            Gdi.SelectObject(dc, oldBitmap);
            Gdi.DeleteObject(bitmap);
            Gdi.DeleteDC(dc);
            return result;
        }

        public static long HalftonePalette()
        {
            long result = Start();
            IntPtr first = GdipCreateHalftonePalette(), second = GdipCreateHalftonePalette();
            result = Mix(result, first != IntPtr.Zero && second != IntPtr.Zero && first != second ? 1 : 0);
            result = Mix(result, Gdi.GetObjectType(first));
            result = Entries(first, 0, 300, result);
            result = Mix(result, Gdi.DeleteObject(first));
            result = Mix(result, Gdi.DeleteObject(first));
            result = Mix(result, Gdi.DeleteObject(second));
            Stop();
            return result;
        }
    }
}
