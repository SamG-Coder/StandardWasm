using System;
using System.Runtime.InteropServices;
using static GdiFixture.Icons;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 483 (lane D2 of #329, decision 0139 addendum, #417): the shared system icons
    // LoadIconW(NULL, IDI_*) and LoadImageW(NULL, ...) return. Pixels go into memory DCs only.
    public static unsafe partial class Kernels
    {
        [DllImport("user32")] static extern IntPtr LoadIconW(IntPtr instance, IntPtr name);
        [DllImport("user32")] static extern IntPtr LoadImageW(IntPtr instance, IntPtr name, int type, int cx, int cy, int flags);
        const int LrShared = 0x8000, LrDefaultSize = 0x40, ImageIcon = 1;

        public static long SystemIconHandles()
        {
            long result = 0;
            for (int id = 32511; id <= 32519; id++)
            {
                SetLastError(0);
                IntPtr icon = LoadIconW(IntPtr.Zero, (IntPtr)id);
                result = Mix(result, icon != IntPtr.Zero ? 1 : 0);
                result = Mix(result, GetLastError());
                result = Mix(result, icon == LoadIconW(IntPtr.Zero, (IntPtr)id) ? 1 : 0);
            }
            IntPtr shield = LoadIconW(IntPtr.Zero, (IntPtr)32518);
            for (int size = 0; size <= 48; size += 16)
                result = Mix(result, LoadImageW(IntPtr.Zero, (IntPtr)32518, ImageIcon, size, size, LrShared | LrDefaultSize) == shield ? 1 : 0);
            SetLastError(0);
            result = Mix(result, LoadImageW(IntPtr.Zero, (IntPtr)32518, ImageIcon, 16, 16, 0) == IntPtr.Zero ? 1 : 0);
            result = Mix(result, GetLastError());
            result = Mix(result, DestroyIcon(shield));                                       // shared: stays
            result = Mix(result, LoadIconW(IntPtr.Zero, (IntPtr)32518) == shield ? 1 : 0);
            return result;
        }

        public static long SystemIconInfo()
        {
            long result = 0;
            IconInfo info;
            BitmapObject bitmap;
            int* pixels = stackalloc int[32 * 32];
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            for (int id = 32512; id <= 32518; id++)
            {
                IntPtr icon = LoadIconW(IntPtr.Zero, (IntPtr)id);
                result = Mix(result, GetIconInfo(icon, &info));
                result = Mix(result, Mix(Mix(info.Icon, info.HotspotX), info.HotspotY));
                Gdi.GetObject(info.Color, sizeof(BitmapObject), &bitmap);
                result = Mix(result, Mix(Mix(bitmap.Width, bitmap.Height), bitmap.BitsPixel));
                BitmapInfoHeader header = new BitmapInfoHeader { Size = 40, Width = 32, Height = -32, Planes = 1, BitCount = 32 };
                result = Mix(result, Gdi.GetDIBits(dc, info.Color, 0, 32, pixels, &header, 0));
                for (int i = 0; i < 32 * 32; i++) result = Mix(result, pixels[i]);
                BitmapInfoHeader maskHeader = new BitmapInfoHeader { Size = 40, Width = 32, Height = -32, Planes = 1, BitCount = 32 };
                result = Mix(result, Gdi.GetDIBits(dc, info.Mask, 0, 32, pixels, &maskHeader, 0));
                for (int i = 0; i < 32 * 32; i++) result = Mix(result, pixels[i]);
                Gdi.DeleteObject(info.Mask);
                Gdi.DeleteObject(info.Color);
            }
            Gdi.DeleteDC(dc);
            return result;
        }

        public static long DrawSystemIcons()
        {
            IntPtr dc = Canvas.Open(7 * 33, 66);
            IntPtr brush = Gdi.CreateSolidBrush(0x336699);
            Rect rect = new Rect { Left = 0, Top = 0, Right = 7 * 33, Bottom = 66 };
            Gdi.FillRect(dc, &rect, brush);
            Gdi.DeleteObject(brush);
            long result = 0;
            for (int i = 0; i < 7; i++)
            {
                IntPtr icon = LoadIconW(IntPtr.Zero, (IntPtr)(32512 + i));
                result = Mix(result, DrawIconEx(dc, i * 33, 0, icon, 0, 0, 0, IntPtr.Zero, 3));
                result = Mix(result, DrawIconEx(dc, i * 33, 33, icon, 16, 16, 0, IntPtr.Zero, 3));
                result = Mix(result, DrawIconEx(dc, i * 33 + 16, 33, icon, 0, 0, 0, IntPtr.Zero, 1));
            }
            return Mix(result, Canvas.Close());
        }

        public static long GdiPlusFromSystemIcon()
        {
            long result = Start();
            IntPtr* slot = stackalloc IntPtr[1];
            int* value = stackalloc int[1];
            result = Mix(result, GdipCreateBitmapFromHICON(LoadIconW(IntPtr.Zero, (IntPtr)32516), slot));
            for (int i = 0; i < 32 * 32; i += 7)
            {
                result = Mix(result, GdipBitmapGetPixel(slot[0], i % 32, i / 32, value));
                result = Mix(result, *value);
            }
            GdipDisposeImage(slot[0]);
            Stop();
            return result;
        }
        [DllImport("user32")] static extern int LookupIconIdFromDirectoryEx(byte* directory, int icon, int cx, int cy, int flags);
        [DllImport("user32")] static extern int LookupIconIdFromDirectory(byte* directory, int icon);

        // GRPICONDIR choices across sizes, depths, LR_MONOCHROME and LR_DEFAULTSIZE.
        public static long IconDirectoryLookup()
        {
            byte* directory = stackalloc byte[6 + 14 * 4];
            // Per set: count, then (width, height, bits, colors) per entry.
            int[] layout = { 3, 16,16,32,0, 32,32,32,0, 48,48,32,0, 0,0,0,0,
                             4, 16,16,8,0, 16,16,32,0, 32,32,4,16, 32,32,32,0,
                             2, 24,24,32,0, 48,48,32,0, 0,0,0,0, 0,0,0,0,
                             3, 256,256,32,0, 64,64,32,0, 16,16,32,0, 0,0,0,0,
                             4, 32,32,1,2, 32,32,4,16, 32,32,8,0, 32,32,24,0,
                             2, 16,32,32,0, 32,16,32,0, 0,0,0,0, 0,0,0,0,
                             2, 32,32,0,16, 32,32,0,0, 0,0,0,0, 0,0,0,0 };
            long result = 0;
            for (int set = 0; set < layout.Length / 17; set++)
            {
                int count = layout[set * 17];
                *(ushort*)directory = 0; *(ushort*)(directory + 2) = 1; *(ushort*)(directory + 4) = (ushort)count;
                for (int i = 0; i < count; i++)
                {
                    byte* p = directory + 6 + 14 * i;
                    int w = layout[set * 17 + 1 + 4 * i], h = layout[set * 17 + 2 + 4 * i];
                    p[0] = (byte)(w == 256 ? 0 : w); p[1] = (byte)(h == 256 ? 0 : h);
                    p[2] = (byte)layout[set * 17 + 4 + 4 * i]; p[3] = 0;
                    *(ushort*)(p + 4) = 1; *(ushort*)(p + 6) = (ushort)layout[set * 17 + 3 + 4 * i];
                    *(uint*)(p + 8) = 100; *(ushort*)(p + 12) = (ushort)(10 + i);
                }
                for (int cx = 0; cx <= 260; cx += cx < 64 ? 2 : 49)
                {
                    result = Mix(result, LookupIconIdFromDirectoryEx(directory, 1, cx, cx, 0));
                    result = Mix(result, LookupIconIdFromDirectoryEx(directory, 1, cx, cx, 1));
                    result = Mix(result, LookupIconIdFromDirectoryEx(directory, 1, cx, cx, 0x40));
                }
                result = Mix(result, LookupIconIdFromDirectoryEx(directory, 1, 16, 32, 0));
                result = Mix(result, LookupIconIdFromDirectoryEx(directory, 1, 40, 20, 0));
                result = Mix(result, LookupIconIdFromDirectory(directory, 1));
            }
            return result;
        }

        static void Entry(byte* p, int width, int height, int bits, int colors, int id)
        {
            p[0] = (byte)width; p[1] = (byte)height; p[2] = (byte)colors; p[3] = 0;
            *(ushort*)(p + 4) = 1; *(ushort*)(p + 6) = (ushort)bits; *(uint*)(p + 8) = 100; *(ushort*)(p + 12) = (ushort)id;
        }

        // Size against depth (#417 part B): a 32x32 entry of depth a (id 1) against a w x h entry
        // of depth b (id 2), in both orders, at target w x h, with and without LR_MONOCHROME.
        // These thresholds fit size cost + 2 x (32 - bits), or 2 x (bits - 1) with LR_MONOCHROME.
        public static long IconDirectoryScores()
        {
            byte* d = stackalloc byte[6 + 14 * 6];
            *(ushort*)d = 0; *(ushort*)(d + 2) = 1; *(ushort*)(d + 4) = 2;
            int[] depths = { 32, 0,  24, 0,  16, 0,  8, 0,  4, 16,  2, 4,  1, 2,  1, 0 };
            long result = 0;
            for (int pair = 0; pair < depths.Length; pair += 2)
                for (int flags = 0; flags <= 1; flags++)
                {
                    int a = flags == 0 ? 32 : 1, aColors = flags == 0 ? 0 : 2;
                    for (int w = 8; w <= 64; w += 1 + w / 32)
                        for (int h = w - 1; h <= w + 1; h++)
                            for (int order = 0; order < 2; order++)
                            {
                                Entry(d + 6 + 14 * order, 32, 32, a, aColors, 1);
                                Entry(d + 20 - 14 * order, w, h, depths[pair], depths[pair + 1], 2);
                                result = Mix(result, LookupIconIdFromDirectoryEx(d, 1, w, h, flags));
                            }
                }
            // Group 1's directory at 16..64.
            *(ushort*)(d + 4) = 6;
            Entry(d + 6, 16, 16, 32, 0, 1); Entry(d + 20, 32, 32, 32, 0, 2); Entry(d + 34, 32, 32, 4, 16, 3);
            Entry(d + 48, 48, 48, 8, 0, 4); Entry(d + 62, 24, 24, 24, 0, 5); Entry(d + 76, 32, 32, 1, 2, 6);
            for (int t = 16; t <= 64; t += 2)
            {
                result = Mix(result, LookupIconIdFromDirectoryEx(d, 1, t, t, 0));
                result = Mix(result, LookupIconIdFromDirectoryEx(d, 1, t, t, 1));
            }
            return result;
        }

        // Cursor directories (CURSORDIR entries: WORD width, WORD height doubled) choose as if
        // read with the icon layout: only width and depth tell entries apart.
        public static long CursorDirectoryLookup()
        {
            byte* d = stackalloc byte[6 + 28];
            *(ushort*)d = 0; *(ushort*)(d + 2) = 2; *(ushort*)(d + 4) = 2;
            int[] sizes = { 32, 64, 32, 32,  32, 128, 32, 64,  48, 96, 32, 64,  16, 32, 32, 64 };
            long result = 0;
            for (int set = 0; set < sizes.Length; set += 4)
                for (int bits = 1; bits <= 32; bits += 31)
                    for (int t = 0; t <= 48; t += 8)
                    {
                        for (int i = 0; i < 2; i++)
                        {
                            byte* p = d + 6 + 14 * i;
                            *(ushort*)p = (ushort)sizes[set + 2 * i]; *(ushort*)(p + 2) = (ushort)sizes[set + 2 * i + 1];
                            *(ushort*)(p + 4) = 1; *(ushort*)(p + 6) = (ushort)(i == 0 ? bits : 32 - bits + 1);
                            *(uint*)(p + 8) = 100; *(ushort*)(p + 12) = (ushort)(i + 1);
                        }
                        result = Mix(result, LookupIconIdFromDirectoryEx(d, 0, t, t, 0));
                        result = Mix(result, LookupIconIdFromDirectoryEx(d, 0, t, t, 0x40));
                        result = Mix(result, LookupIconIdFromDirectoryEx(d, 0, t, t, 1));
                    }
            return Mix(result, LookupIconIdFromDirectory(d, 0));
        }
    }
}
