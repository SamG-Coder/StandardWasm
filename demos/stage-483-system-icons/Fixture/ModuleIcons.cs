using System;
using System.Runtime.InteropServices;
using static GdiFixture.Icons;
using static GdiFixture.Plus;

namespace GdiFixture
{
    // Stage 483 part B (lane D2 of #329, decision 0139 part 2b, #417): LoadIconW and LoadImageW
    // with an hInstance, reading the fixture's own Win32 resources (IconResources.res, written by
    // make-icon-resources.mjs). On Windows the CLR maps the fixture DLL through the loader, so
    // GetModuleHandleW finds it. Pixels go into memory DCs only.
    public static unsafe partial class Kernels
    {
        [DllImport("kernel32")] static extern IntPtr GetModuleHandleW(char* name);
        [DllImport("user32")] static extern IntPtr LoadIconW(IntPtr instance, char* name);
        [DllImport("user32")] static extern IntPtr LoadImageW(IntPtr instance, char* name, int type, int cx, int cy, int flags);
        const int ImageCursor = 2;

        static IntPtr Module()
        {
            fixed (char* name = "SystemIconFixture.dll") return GetModuleHandleW(name);
        }

        static IntPtr LoadNamed(string text)
        {
            fixed (char* name = text) return LoadIconW(Module(), name);
        }

        // An icon's GetIconInfo fields, its color bitmap's size and depth and every color pixel (a
        // monochrome icon has none), its mask bitmap's size and pixels (twice as tall for a
        // monochrome icon); or the last error when the load failed.
        static long Describe(long result, IntPtr icon)
        {
            if (icon == IntPtr.Zero) return Mix(Mix(result, -1), GetLastError());
            IconInfo info;
            result = Mix(result, GetIconInfo(icon, &info));
            result = Mix(result, Mix(Mix(info.Icon, info.HotspotX), info.HotspotY));
            result = Mix(result, info.Color == IntPtr.Zero ? 1 : 0);
            int* pixels = stackalloc int[48 * 96];
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            for (int part = 0; part < 2; part++)
            {
                IntPtr bitmapHandle = part == 0 ? info.Color : info.Mask;
                if (bitmapHandle == IntPtr.Zero) continue;
                BitmapObject bitmap;
                Gdi.GetObject(bitmapHandle, sizeof(BitmapObject), &bitmap);
                result = Mix(result, Mix(Mix(bitmap.Width, bitmap.Height), bitmap.BitsPixel));
                BitmapInfoHeader header = new BitmapInfoHeader { Size = 40, Width = bitmap.Width, Height = -bitmap.Height, Planes = 1, BitCount = 32 };
                result = Mix(result, Gdi.GetDIBits(dc, bitmapHandle, 0, bitmap.Height, pixels, &header, 0));
                for (int i = 0; i < bitmap.Width * bitmap.Height; i++) result = Mix(result, pixels[i]);
                Gdi.DeleteObject(bitmapHandle);
            }
            Gdi.DeleteDC(dc);
            return result;
        }

        // Shared and unshared handles, LoadIconW = LoadImageW(LR_SHARED | LR_DEFAULTSIZE),
        // destroying shared icons, names, and the errors for missing resources.
        public static long ModuleIconHandles()
        {
            IntPtr module = Module();
            long result = module != IntPtr.Zero ? 1 : 0;
            IntPtr shared = LoadIconW(module, (char*)1);
            result = Mix(result, shared != IntPtr.Zero && shared == LoadIconW(module, (char*)1) ? 1 : 0);
            result = Mix(result, LoadImageW(module, (char*)1, ImageIcon, 0, 0, LrShared | LrDefaultSize) == shared ? 1 : 0);
            result = Mix(result, LoadImageW(module, (char*)1, ImageIcon, 32, 32, LrShared) == shared ? 1 : 0);
            result = Mix(result, LoadNamed("#1") == shared ? 1 : 0);
            IntPtr small = LoadImageW(module, (char*)1, ImageIcon, 16, 16, LrShared);
            result = Mix(result, small == LoadImageW(module, (char*)1, ImageIcon, 16, 16, LrShared) ? 1 : 0);
            result = Mix(result, small == shared ? 1 : 0);
            IntPtr first = LoadImageW(module, (char*)1, ImageIcon, 32, 32, 0), second = LoadImageW(module, (char*)1, ImageIcon, 32, 32, 0);
            result = Mix(result, first != second && first != shared ? 1 : 0);
            result = Mix(result, DestroyIcon(shared));
            result = Mix(result, LoadIconW(module, (char*)1) == shared ? 1 : 0);
            IconInfo info;
            result = Mix(result, GetIconInfo(shared, &info));
            Gdi.DeleteObject(info.Mask);
            Gdi.DeleteObject(info.Color);
            result = Mix(result, DestroyIcon(first));
            SetLastError(0);
            result = Mix(result, DestroyIcon(first));
            result = Mix(result, GetLastError());
            DestroyIcon(second);
            IntPtr cursor = LoadImageW(module, (char*)30, ImageCursor, 0, 0, LrShared | LrDefaultSize);
            result = Mix(result, cursor != IntPtr.Zero && cursor == LoadImageW(module, (char*)30, ImageCursor, 0, 0, LrShared | LrDefaultSize) ? 1 : 0);
            // Missing ids and names, an id with only RT_ICON, and each kind's group asked as the other.
            int[] missing = { 99, 2, 30 };
            foreach (int id in missing)
            {
                SetLastError(0);
                result = Mix(result, LoadIconW(module, (char*)id) == IntPtr.Zero ? 1 : 0);
                result = Mix(result, GetLastError());
            }
            SetLastError(0);
            result = Mix(result, LoadNamed("NOPE") == IntPtr.Zero ? 1 : 0);
            result = Mix(result, GetLastError());
            SetLastError(0);
            result = Mix(result, LoadImageW(module, (char*)1, ImageCursor, 32, 32, 0) == IntPtr.Zero ? 1 : 0);
            return Mix(result, GetLastError());
        }

        // Which image each request chooses from group 1 (16/32-bpp, 32/32-bpp, 32/4-bpp, 48/8-bpp,
        // 24/24-bpp, 32/1-bpp), and the one-image groups of the other depths, at sizes needing no
        // resampling.
        public static long ModuleIconSelection()
        {
            IntPtr module = Module();
            long result = 0;
            int[] requests = { 0, 0, 0,  0, 0, LrDefaultSize,  16, 16, 0,  32, 32, 0,  48, 48, 0,  48, 48, LrDefaultSize };
            for (int i = 0; i < requests.Length; i += 3)
            {
                SetLastError(0);
                result = Describe(result, LoadImageW(module, (char*)1, ImageIcon, requests[i], requests[i + 1], requests[i + 2]));
            }
            result = Describe(result, LoadIconW(module, (char*)1));
            for (int id = 40; id <= 42; id++) result = Describe(result, LoadImageW(module, (char*)id, ImageIcon, 0, 0, 0));
            return result;
        }

        // Language fallback: en-US only, de-DE only, de-DE + en-US, de-DE + fr-FR, neutral + en-US.
        public static long ModuleIconLanguages()
        {
            long result = 0;
            for (int id = 20; id <= 24; id++) result = Describe(result, LoadIconW(Module(), (char*)id));
            return result;
        }

        // String names: exact, lowercase and "#1".
        public static long ModuleIconNames()
        {
            long result = Describe(0, LoadNamed("APPICON"));
            result = Describe(result, LoadNamed("appicon"));
            return Describe(result, LoadNamed("#1"));
        }

        // RT_GROUP_CURSOR 30: a 1-bpp and a 32-bpp alpha cursor with their own hotspots.
        public static long ModuleCursors()
        {
            IntPtr module = Module();
            long result = Describe(0, LoadImageW(module, (char*)30, ImageCursor, 0, 0, LrDefaultSize));
            result = Describe(result, LoadImageW(module, (char*)30, ImageCursor, 0, 0, 0));
            return Describe(result, LoadImageW(module, (char*)30, ImageCursor, 32, 32, LrShared));
        }

        // DrawIconEx of module icons and cursors at their sizes, and stretched by whole factors.
        public static long DrawModuleIcons()
        {
            IntPtr module = Module();
            IntPtr dc = Canvas.Open(200, 100);
            IntPtr brush = Gdi.CreateSolidBrush(0x336699);
            Rect rect = new Rect { Left = 0, Top = 0, Right = 200, Bottom = 100 };
            Gdi.FillRect(dc, &rect, brush);
            Gdi.DeleteObject(brush);
            long result = 0;
            result = Mix(result, DrawIconEx(dc, 0, 0, LoadImageW(module, (char*)1, ImageIcon, 16, 16, 0), 0, 0, 0, IntPtr.Zero, 3));
            result = Mix(result, DrawIconEx(dc, 16, 0, LoadIconW(module, (char*)1), 0, 0, 0, IntPtr.Zero, 3));
            result = Mix(result, DrawIconEx(dc, 48, 0, LoadImageW(module, (char*)1, ImageIcon, 48, 48, 0), 0, 0, 0, IntPtr.Zero, 3));
            result = Mix(result, DrawIconEx(dc, 96, 0, LoadImageW(module, (char*)40, ImageIcon, 0, 0, 0), 0, 0, 0, IntPtr.Zero, 3));
            result = Mix(result, DrawIconEx(dc, 128, 0, LoadImageW(module, (char*)41, ImageIcon, 0, 0, 0), 0, 0, 0, IntPtr.Zero, 3));
            result = Mix(result, DrawIconEx(dc, 152, 0, LoadImageW(module, (char*)42, ImageIcon, 0, 0, 0), 0, 0, 0, IntPtr.Zero, 3));
            result = Mix(result, DrawIconEx(dc, 0, 50, LoadImageW(module, (char*)1, ImageIcon, 16, 16, 0), 32, 32, 0, IntPtr.Zero, 3));
            result = Mix(result, DrawIconEx(dc, 32, 50, LoadImageW(module, (char*)1, ImageIcon, 16, 16, 0), 48, 48, 0, IntPtr.Zero, 3));
            result = Mix(result, DrawIconEx(dc, 80, 50, LoadImageW(module, (char*)30, ImageCursor, 0, 0, LrDefaultSize), 0, 0, 0, IntPtr.Zero, 3));
            result = Mix(result, DrawIconEx(dc, 112, 50, LoadIconW(module, (char*)24), 0, 0, 0, IntPtr.Zero, 3));
            return Mix(result, Canvas.Close());
        }

        public static long GdiPlusFromModuleIcon()
        {
            long result = Start();
            IntPtr* slot = stackalloc IntPtr[1];
            int* value = stackalloc int[1];
            result = Mix(result, GdipCreateBitmapFromHICON(LoadImageW(Module(), (char*)41, ImageIcon, 0, 0, 0), slot));
            for (int i = 0; i < 24 * 24; i += 5)
            {
                result = Mix(result, GdipBitmapGetPixel(slot[0], i % 24, i / 24, value));
                result = Mix(result, *value);
            }
            GdipDisposeImage(slot[0]);
            Stop();
            return result;
        }

        // Windows resamples a chosen image of another size; the host reports it as a named error.
        public static long ModuleIconResampling()
        {
            SetLastError(0);
            return Describe(0, LoadImageW(Module(), (char*)1, ImageIcon, 24, 24, 0));
        }
    }
}
