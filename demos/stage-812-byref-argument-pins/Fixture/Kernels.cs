using System;
using System.Runtime.InteropServices;

namespace ByrefArgumentPins
{
    // CsWin32's friendly overloads (System.Private.Windows.Core and System.Windows.Forms.Primitives) pin
    // a ref/in parameter with `fixed (T* p = &arg)` and pass the pointer to the P/Invoke:
    //     ldarg N; stloc P (pinned T&); ldloc P; conv.u; ...; call native
    public struct RECT { public int left, top, right, bottom; }
    public struct NONCLIENTMETRICSW_HEAD { public uint cbSize; public int iBorderWidth, iScrollWidth, iScrollHeight, iCaptionWidth, iCaptionHeight; }

    public static unsafe class Native
    {
        [DllImport("user32", EntryPoint = "SystemParametersInfoW", ExactSpelling = true)]
        static extern int SystemParametersInfoW(uint action, uint param, void* value, uint winIni);
        [DllImport("uxtheme", ExactSpelling = true)]
        static extern nint OpenThemeData(nint hwnd, char* classList);
        // As CsWin32 passes it: a pinned string.
        public static nint OpenTheme(string classList) { fixed (char* text = classList) return OpenThemeData(0, text); }
        [DllImport("uxtheme", ExactSpelling = true)]
        public static extern int CloseThemeData(nint theme);
        [DllImport("gdi32", ExactSpelling = true)]
        public static extern nint CreateCompatibleDC(nint hdc);
        [DllImport("gdi32", ExactSpelling = true)]
        public static extern nint CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, void* bits);
        [DllImport("gdi32", ExactSpelling = true)]
        public static extern nint SelectObject(nint hdc, nint gdiObject);
        [DllImport("gdi32", ExactSpelling = true)]
        public static extern uint GetPixel(nint hdc, int x, int y);
        [DllImport("gdi32", ExactSpelling = true)]
        public static extern int DeleteDC(nint hdc);
        [DllImport("gdi32", ExactSpelling = true)]
        public static extern int DeleteObject(nint gdiObject);
        [DllImport("uxtheme", ExactSpelling = true)]
        static extern int DrawThemeBackground(nint theme, nint hdc, int part, int state, RECT* rect, RECT* clip);
        [DllImport("uxtheme", ExactSpelling = true)]
        static extern int GetThemeBackgroundContentRect(nint theme, nint hdc, int part, int state, RECT* bounds, RECT* content);

        // PInvokeCore.SystemParametersInfo<T>(SPI, ref T).
        public static bool SystemParametersInfo<T>(uint action, ref T value) where T : unmanaged
        {
            fixed (void* pointer = &value) return SystemParametersInfoW(action, 0, pointer, 0) != 0;
        }

        // PInvoke.DrawThemeBackground(HTHEME, HDC, int, int, in RECT, RECT?).
        public static int DrawThemeBackground(nint theme, nint hdc, int part, int state, in RECT rect, RECT? clip)
        {
            fixed (RECT* rectPointer = &rect)
            {
                RECT clipValue = clip.GetValueOrDefault();
                return DrawThemeBackground(theme, hdc, part, state, rectPointer, clip.HasValue ? &clipValue : null);
            }
        }

        // PInvoke.GetThemeBackgroundContentRect(HTHEME, HDC, int, int, in RECT, out RECT).
        public static int GetThemeBackgroundContentRect(nint theme, nint hdc, int part, int state, in RECT bounds, out RECT content)
        {
            fixed (RECT* contentPointer = &content)
            fixed (RECT* boundsPointer = &bounds)
                return GetThemeBackgroundContentRect(theme, hdc, part, state, boundsPointer, contentPointer);
        }
    }

    public static class Probe
    {
        const uint SPI_GETWHEELSCROLLLINES = 0x0068, SPI_GETMOUSEHOVERWIDTH = 0x0062;

        // SystemParametersInfo<T> with T = uint and int (the WinForms SystemInformation getters).
        public static int WheelLines()
        {
            uint lines = 99;
            bool ok = Native.SystemParametersInfo(SPI_GETWHEELSCROLLLINES, ref lines);
            return (ok ? 1 : 0) + 2 * (int)lines;
        }
        public static int HoverWidth()
        {
            int width = -1;
            bool ok = Native.SystemParametersInfo(SPI_GETMOUSEHOVERWIDTH, ref width);
            return (ok ? 1 : 0) + 2 * width;
        }
        // An invalid theme handle: Windows fails with E_HANDLE without touching the output.
        public static int ContentRectInvalidTheme()
        {
            var bounds = new RECT { left = 1, top = 2, right = 30, bottom = 20 };
            RECT content;
            int hr = Native.GetThemeBackgroundContentRect(0, 0, 1, 1, in bounds, out content);
            return hr;
        }
        public static int DrawInvalidTheme()
        {
            var rect = new RECT { left = 0, top = 0, right = 10, bottom = 10 };
            return Native.DrawThemeBackground(0, 0, 1, 1, in rect, null) ^ Native.DrawThemeBackground(0, 0, 1, 1, in rect, rect);
        }
        // A real theme (OpenThemeData(NULL, "BUTTON")): the content rectangle the lent `out RECT` receives, read from the
        // lent `in RECT` bounds (BP_PUSHBUTTON, PBS_NORMAL).
        public static int ContentRect()
        {
            nint theme = Native.OpenTheme("BUTTON");
            if (theme == 0) return -1;
            var bounds = new RECT { left = 3, top = 4, right = 83, bottom = 30 };
            RECT content;
            int hr = Native.GetThemeBackgroundContentRect(theme, 0, 1, 1, in bounds, out content);
            Native.CloseThemeData(theme);
            return hr + 1000 * content.left + 100000 * content.top + 7 * content.right + 13 * content.bottom;
        }
        // A push button drawn through the lent `in RECT`, with and without a clip, then read back by GetPixel.
        public static unsafe int DrawButton()
        {
            nint theme = Native.OpenTheme("BUTTON");
            if (theme == 0) return -1;
            nint dc = Native.CreateCompatibleDC(0), bitmap = Native.CreateBitmap(40, 20, 1, 32, null), previous = Native.SelectObject(dc, bitmap);
            var rect = new RECT { left = 0, top = 0, right = 40, bottom = 20 };
            int hr = Native.DrawThemeBackground(theme, dc, 1, 1, in rect, null);
            uint unclipped = Native.GetPixel(dc, 20, 10) ^ Native.GetPixel(dc, 0, 10) * 3;
            var clip = new RECT { left = 0, top = 0, right = 10, bottom = 20 };
            int hr2 = Native.DrawThemeBackground(theme, dc, 1, 2, in rect, clip);   // PBS_HOT, only the left 10 columns
            uint clipped = Native.GetPixel(dc, 5, 10) * 5 ^ Native.GetPixel(dc, 30, 10) * 7;
            Native.SelectObject(dc, previous);
            Native.DeleteObject(bitmap);
            Native.DeleteDC(dc);
            Native.CloseThemeData(theme);
            return hr + 2 * hr2 + (int)(unclipped * 11 + clipped);
        }
        public static int All() => 3 * ContentRect() + 5 * DrawButton() + WheelLines() + 8 * HoverWidth() + 7 * ContentRectInvalidTheme() + 11 * DrawInvalidTheme();
    }
}
