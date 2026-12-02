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
    }
}
