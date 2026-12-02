using System;
using System.Runtime.InteropServices;

namespace GdiFixture
{
    // gdi32's palette entries and GDI+'s halftone palette (Stage 482, decision 0140).
    public static unsafe class Palettes
    {
        [DllImport("gdi32")] public static extern IntPtr CreatePalette(byte* logPalette);
        [DllImport("gdi32")] public static extern int GetPaletteEntries(IntPtr palette, int start, int count, int* entries);
        [DllImport("gdi32")] public static extern int SetPaletteEntries(IntPtr palette, int start, int count, int* entries);
        [DllImport("gdi32")] public static extern int GetNearestPaletteIndex(IntPtr palette, int color);
        [DllImport("gdi32")] public static extern IntPtr SelectPalette(IntPtr dc, IntPtr palette, int forceBackground);
        [DllImport("gdi32")] public static extern int RealizePalette(IntPtr dc);
        [DllImport("gdi32")] public static extern int GetSystemPaletteEntries(IntPtr dc, int start, int count, int* entries);
        [DllImport("gdiplus")] public static extern IntPtr GdipCreateHalftonePalette();
    }
}
