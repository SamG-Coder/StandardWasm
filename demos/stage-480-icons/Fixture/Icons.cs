using System;
using System.Runtime.InteropServices;

namespace GdiFixture
{
    [StructLayout(LayoutKind.Sequential)]
    public struct IconInfo { public int Icon, HotspotX, HotspotY; public IntPtr Mask, Color; }

    // user32's icon entries and the last-error pair (Stage 480, decision 0139).
    public static unsafe class Icons
    {
        [DllImport("user32")] public static extern IntPtr CreateIconFromResourceEx(byte* bits, int size, int icon, int version, int cx, int cy, int flags);
        [DllImport("user32")] public static extern int GetIconInfo(IntPtr icon, IconInfo* info);
        [DllImport("user32")] public static extern int DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int cx, int cy, int step, IntPtr brush, int flags);
        [DllImport("user32")] public static extern IntPtr CopyImage(IntPtr image, int type, int cx, int cy, int flags);
        [DllImport("user32")] public static extern int DestroyIcon(IntPtr icon);
        [DllImport("user32")] public static extern int DestroyCursor(IntPtr cursor);
        [DllImport("user32")] public static extern IntPtr LoadCursorW(IntPtr instance, IntPtr name);
        [DllImport("kernel32")] public static extern int GetLastError();
        [DllImport("kernel32")] public static extern void SetLastError(int code);

        // Writes an icon image (BITMAPINFOHEADER, color table, bottom-up XOR rows, AND rows) for a
        // width x height icon at bpp into buffer and returns its size. colors holds the pixel
        // values (palette indices below 16 bpp, 0xAARRGGBB at 32 bpp, 0xRRGGBB at 24 bpp) top-down;
        // mask holds one AND bit per pixel, top-down. A cursor image starts with its hotspot.
        public static int Image(byte* buffer, int width, int height, int bpp, int* colors, byte* mask, int* palette, int paletteCount,
            bool cursor, int hotspotX, int hotspotY)
        {
            int at = 0;
            if (cursor) { WriteShort(buffer, 0, hotspotX); WriteShort(buffer, 2, hotspotY); at = 4; }
            WriteInt(buffer, at, 40); WriteInt(buffer, at + 4, width); WriteInt(buffer, at + 8, height * 2);
            WriteShort(buffer, at + 12, 1); WriteShort(buffer, at + 14, bpp);
            for (int i = 16; i < 40; i += 4) WriteInt(buffer, at + i, 0);
            WriteInt(buffer, at + 32, paletteCount);
            at += 40;
            for (int i = 0; i < paletteCount; i++) { WriteInt(buffer, at, palette[i]); at += 4; }
            int xorStride = (width * bpp + 31) / 32 * 4, andStride = (width + 31) / 32 * 4;
            for (int row = height - 1; row >= 0; row--)
            {
                for (int i = 0; i < xorStride; i++) buffer[at + i] = 0;
                for (int x = 0; x < width; x++)
                {
                    int value = colors[row * width + x];
                    if (bpp == 32) WriteInt(buffer, at + 4 * x, value);
                    else if (bpp == 24) { buffer[at + 3 * x] = (byte)value; buffer[at + 3 * x + 1] = (byte)(value >> 8); buffer[at + 3 * x + 2] = (byte)(value >> 16); }
                    else
                    {
                        int bit = x * bpp;
                        buffer[at + bit / 8] |= (byte)(value << (8 - bpp - bit % 8));
                    }
                }
                at += xorStride;
            }
            for (int row = height - 1; row >= 0; row--)
            {
                for (int i = 0; i < andStride; i++) buffer[at + i] = 0;
                for (int x = 0; x < width; x++) if (mask[row * width + x] != 0) buffer[at + x / 8] |= (byte)(0x80 >> (x % 8));
                at += andStride;
            }
            return at;
        }

        static void WriteInt(byte* p, int at, int value) { p[at] = (byte)value; p[at + 1] = (byte)(value >> 8); p[at + 2] = (byte)(value >> 16); p[at + 3] = (byte)(value >> 24); }
        static void WriteShort(byte* p, int at, int value) { p[at] = (byte)value; p[at + 1] = (byte)(value >> 8); }
    }
}
