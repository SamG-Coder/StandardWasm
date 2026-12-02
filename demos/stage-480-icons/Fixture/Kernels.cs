using System;
using static GdiFixture.Icons;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 480 (lane D2 of #329, decision 0139): user32 icons and created cursors. Icon images
    // are built in memory; drawing goes into 32-bpp memory DCs only (no window). Each kernel
    // hashes return values, last errors and the pixels drawn.
    public static unsafe class Kernels
    {
        const int Background = 0x336699;
        const int DiMask = 1, DiImage = 2, DiNormal = 3;

        // A 4x4 icon (or cursor) at bpp with a fixed pattern of colors and AND bits.
        static IntPtr Make(int bpp, bool cursor, bool withAlpha)
        {
            byte* buffer = stackalloc byte[512];
            int* colors = stackalloc int[16];
            int* palette = stackalloc int[16];
            byte* mask = stackalloc byte[16];
            int paletteCount = bpp <= 8 ? (1 << (bpp < 4 ? bpp : 4)) : 0;
            for (int i = 0; i < 16; i++) palette[i] = (i * 0x10203 * 13) & 0xffffff;
            palette[0] = 0; palette[1] = 0xffffff;
            int seed = 0x5a3c96;
            for (int i = 0; i < 16; i++)
            {
                seed = unchecked(seed * 1103515245 + 12345);
                if (bpp <= 8) colors[i] = (seed >> 16) & (paletteCount - 1);
                else if (bpp == 24) colors[i] = (seed >> 4) & 0xffffff;
                else colors[i] = withAlpha ? ((seed >> 4) & 0xffffff) | ((i * 17) << 24) : (seed >> 4) & 0xffffff;
                mask[i] = (byte)((i * 7 + 3) % 5 == 0 ? 1 : 0);
            }
            if (withAlpha) { colors[3] = 0; colors[5] = unchecked((int)0xfe123456); colors[6] = 0x01ffffff; }
            int size = Image(buffer, 4, 4, bpp, colors, mask, palette, paletteCount, cursor, 1, 3);
            return CreateIconFromResourceEx(buffer, size, cursor ? 0 : 1, 0x00030000, 0, 0, 0);
        }

        static IntPtr Canvas6(int width, int height)
        {
            IntPtr dc = Canvas.Open(width, height);
            IntPtr brush = Gdi.CreateSolidBrush(Background);
            Rect rect = new Rect { Left = 0, Top = 0, Right = width, Bottom = height };
            Gdi.FillRect(dc, &rect, brush);
            Gdi.DeleteObject(brush);
            return dc;
        }

        public static long ImageFormats()
        {
            IntPtr dc = Canvas6(30, 10);
            long result = 0;
            int* depths = stackalloc int[6];
            depths[0] = 1; depths[1] = 4; depths[2] = 8; depths[3] = 24; depths[4] = 32; depths[5] = 32;
            for (int i = 0; i < 6; i++)
            {
                IntPtr icon = Make(depths[i], false, i == 5);
                result = Mix(result, icon != IntPtr.Zero ? 1 : 0);
                result = Mix(result, DrawIconEx(dc, i * 5, 0, icon, 0, 0, 0, IntPtr.Zero, DiImage));
                result = Mix(result, DrawIconEx(dc, i * 5, 5, icon, 0, 0, 0, IntPtr.Zero, DiMask));
                DestroyIcon(icon);
            }
            return Mix(result, Canvas.Close());
        }

        public static long DrawModes()
        {
            IntPtr dc = Canvas6(24, 16);
            IntPtr alpha = Make(32, false, true), plain = Make(32, false, false), indexed = Make(4, false, false);
            long result = DrawIconEx(dc, 0, 0, alpha, 0, 0, 0, IntPtr.Zero, DiNormal);
            result = Mix(result, DrawIconEx(dc, 5, 0, plain, 0, 0, 0, IntPtr.Zero, DiNormal));
            result = Mix(result, DrawIconEx(dc, 10, 0, indexed, 0, 0, 0, IntPtr.Zero, DiNormal));
            result = Mix(result, DrawIconEx(dc, 15, 0, alpha, 0, 0, 0, IntPtr.Zero, 0));          // no mode: nothing
            result = Mix(result, DrawIconEx(dc, 0, 5, alpha, 8, 8, 0, IntPtr.Zero, DiNormal));    // 2x
            result = Mix(result, DrawIconEx(dc, 9, 5, plain, 8, 8, 0, IntPtr.Zero, DiNormal));
            result = Mix(result, DrawIconEx(dc, 18, 5, indexed, 4, 8, 0, IntPtr.Zero, DiNormal));
            Gdi.SetViewportOrgEx(dc, 1, 1, null);
            Gdi.IntersectClipRect(dc, 18, 12, 21, 15);
            result = Mix(result, DrawIconEx(dc, 17, 11, alpha, 0, 0, 0, IntPtr.Zero, DiNormal));  // origin and clip
            result = Mix(result, DrawIconEx(dc, 19, 11, plain, 0, 0, 0, IntPtr.Zero, DiNormal));
            DestroyIcon(alpha); DestroyIcon(plain); DestroyIcon(indexed);
            return Mix(result, Canvas.Close());
        }

        public static long Cursors()
        {
            IntPtr dc = Canvas6(12, 6);
            IntPtr cursor = Make(32, true, true), plain = Make(8, true, false);
            long result = Mix(cursor != IntPtr.Zero ? 1 : 0, plain != IntPtr.Zero ? 1 : 0);
            result = Mix(result, DrawIconEx(dc, 0, 0, cursor, 0, 0, 0, IntPtr.Zero, DiNormal));
            result = Mix(result, DrawIconEx(dc, 6, 0, plain, 0, 0, 0, IntPtr.Zero, DiNormal));
            result = Mix(result, DestroyCursor(cursor));
            result = Mix(result, DestroyIcon(plain));
            return Mix(result, Canvas.Close());
        }

        public static long Lifetime()
        {
            IntPtr icon = Make(32, false, true);
            SetLastError(0);
            long result = DestroyIcon(icon);
            result = Mix(result, GetLastError());
            result = Mix(result, DestroyIcon(icon));                                              // already destroyed
            result = Mix(result, GetLastError());
            SetLastError(0);
            result = Mix(result, DrawIconEx(Canvas6(2, 2), 0, 0, icon, 0, 0, 0, IntPtr.Zero, DiNormal));
            result = Mix(result, GetLastError());
            Canvas.Close();
            IntPtr arrow = LoadCursorW(IntPtr.Zero, (IntPtr)32512);
            SetLastError(0);
            result = Mix(result, DestroyCursor(arrow));                                         // shared: stays
            result = Mix(result, DestroyIcon(arrow));
            result = Mix(result, GetLastError());
            result = Mix(result, LoadCursorW(IntPtr.Zero, (IntPtr)32512) == arrow ? 1 : 0);
            IntPtr source = Make(8, false, false);
            IntPtr copy = CopyImage(source, 1, 0, 0, 0);
            result = Mix(result, copy != IntPtr.Zero && copy != source ? 1 : 0);
            IntPtr moved = CopyImage(source, 1, 0, 0, 8);                                       // LR_COPYDELETEORG
            result = Mix(result, moved != IntPtr.Zero ? 1 : 0);
            SetLastError(0);
            result = Mix(result, DestroyIcon(source));                                          // deleted by the copy
            result = Mix(result, GetLastError());
            result = Mix(result, DestroyIcon(copy));
            result = Mix(result, DestroyIcon(moved));
            SetLastError(0);
            result = Mix(result, CopyImage(IntPtr.Zero, 1, 0, 0, 0) == IntPtr.Zero ? 1 : 0);
            result = Mix(result, GetLastError());
            return result;
        }

        public static long GdiPlusFromIcon()
        {
            long result = Start();
            IntPtr alpha = Make(32, false, true), indexed = Make(8, false, false);
            IntPtr* slot = stackalloc IntPtr[1];
            int* value = stackalloc int[1];
            for (int k = 0; k < 2; k++)
            {
                result = Mix(result, GdipCreateBitmapFromHICON(k == 0 ? alpha : indexed, slot));
                result = Mix(result, GdipGetImagePixelFormat(slot[0], value));
                result = Mix(result, *value);
                for (int i = 0; i < 16; i++)
                {
                    result = Mix(result, GdipBitmapGetPixel(slot[0], i % 4, i / 4, value));
                    result = Mix(result, *value);
                }
                GdipDisposeImage(slot[0]);
            }
            DestroyIcon(alpha); DestroyIcon(indexed);
            Stop();
            return result;
        }
        public static long IconInfoBitmaps()
        {
            long result = 0;
            IconInfo info;
            BitmapObject bitmap;
            int* pixels = stackalloc int[16];
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            for (int k = 0; k < 3; k++)
            {
                IntPtr icon = k == 0 ? Make(32, false, true) : k == 1 ? Make(8, false, false) : Make(32, true, true);
                result = Mix(result, GetIconInfo(icon, &info));
                result = Mix(result, Mix(Mix(info.Icon, info.HotspotX), info.HotspotY));
                result = Mix(result, Gdi.GetObject(info.Mask, sizeof(BitmapObject), &bitmap));
                result = Mix(result, Mix(Mix(Mix(bitmap.Width, bitmap.Height), bitmap.BitsPixel), bitmap.Planes));
                result = Mix(result, Gdi.GetObject(info.Color, sizeof(BitmapObject), &bitmap));
                result = Mix(result, Mix(Mix(Mix(bitmap.Width, bitmap.Height), bitmap.BitsPixel), bitmap.Planes));
                BitmapInfoHeader header = new BitmapInfoHeader { Size = 40, Width = 4, Height = -4, Planes = 1, BitCount = 32 };
                result = Mix(result, Gdi.GetDIBits(dc, info.Color, 0, 4, pixels, &header, 0));
                for (int i = 0; i < 16; i++) result = Mix(result, pixels[i]);
                BitmapInfoHeader maskHeader = new BitmapInfoHeader { Size = 40, Width = 4, Height = -4, Planes = 1, BitCount = 32 };
                result = Mix(result, Gdi.GetDIBits(dc, info.Mask, 0, 4, pixels, &maskHeader, 0));
                for (int i = 0; i < 16; i++) result = Mix(result, pixels[i]);
                result = Mix(result, Gdi.DeleteObject(info.Mask));
                result = Mix(result, Gdi.DeleteObject(info.Color));
                DestroyIcon(icon);
            }
            Gdi.DeleteDC(dc);
            return result;
        }
        // 1-bpp bitmaps (gdi-host, decision 0139): creation, GetObject, GetDIBits and use as a
        // BitBlt/StretchBlt source, where 0 bits take the destination's text color and 1 bits its
        // background color.
        public static long MonochromeBitmaps()
        {
            byte* bits = stackalloc byte[8];
            bits[0] = 0xa5; bits[1] = 0; bits[2] = 0x3c; bits[3] = 0; bits[4] = 0xf0; bits[5] = 0; bits[6] = 0x0f; bits[7] = 0;
            IntPtr mono = Gdi.CreateBitmap(8, 4, 1, 1, bits);
            BitmapObject bitmap;
            long result = Gdi.GetObject(mono, sizeof(BitmapObject), &bitmap);
            result = Mix(result, Mix(Mix(Mix(bitmap.Width, bitmap.Height), Mix(bitmap.WidthBytes, bitmap.BitsPixel)), Mix(bitmap.Planes, bitmap.Bits)));
            result = Mix(result, Gdi.GetObjectType(mono));
            IntPtr source = Gdi.CreateCompatibleDC(IntPtr.Zero);
            int* pixels = stackalloc int[32];
            BitmapInfoHeader header = new BitmapInfoHeader { Size = 40, Width = 8, Height = -4, Planes = 1, BitCount = 32 };
            result = Mix(result, Gdi.GetDIBits(source, mono, 0, 4, pixels, &header, 0));
            for (int i = 0; i < 32; i++) result = Mix(result, pixels[i]);
            IntPtr previous = Gdi.SelectObject(source, mono);
            result = Mix(result, previous != IntPtr.Zero ? 1 : 0);
            IntPtr dc = Canvas6(20, 8);
            Gdi.SetTextColor(dc, 0x0000ff);
            Gdi.SetBkColor(dc, 0x00ff00);
            Gdi.SetTextColor(source, 0xff0000);
            Gdi.SetBkColor(source, 0xffffff);
            result = Mix(result, Gdi.BitBlt(dc, 1, 0, 8, 4, source, 0, 0, 0x00CC0020));
            result = Mix(result, Gdi.BitBlt(dc, 10, 0, 8, 4, source, 0, 0, 0x008800C6));       // SRCAND
            result = Mix(result, Gdi.StretchBlt(dc, 0, 4, 16, 4, source, 2, 0, 4, 2, 0x00CC0020)); // 4x2 -> 16x4
            Gdi.SelectObject(source, previous);
            Gdi.DeleteDC(source);
            result = Mix(result, Gdi.DeleteObject(mono));
            return Mix(result, Canvas.Close());
        }
    }
}
