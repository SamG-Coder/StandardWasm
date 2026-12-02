using System;
using System.Runtime.InteropServices;
using static GdiFixture.Icons;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 483 (lane D2 of #329, decision 0139 addendum, #417): the shared system icons
    // LoadIconW(NULL, IDI_*) and LoadImageW(NULL, ...) return. Pixels go into memory DCs only.
    public static unsafe class Kernels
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
    }
}
