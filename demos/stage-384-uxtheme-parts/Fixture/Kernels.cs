using System;
using System.Runtime.InteropServices;

namespace GdiFixture
{
    public static unsafe class Theme
    {
        [DllImport("uxtheme")] public static extern IntPtr OpenThemeData(IntPtr window, ushort* classList);
        [DllImport("uxtheme")] public static extern IntPtr OpenThemeDataForDpi(IntPtr window, ushort* classList, int dpi);
        [DllImport("uxtheme")] public static extern int CloseThemeData(IntPtr theme);
        [DllImport("uxtheme")] public static extern int IsAppThemed();
        [DllImport("uxtheme")] public static extern int GetThemeAppProperties();
        [DllImport("uxtheme")] public static extern int GetCurrentThemeName(ushort* file, int fileLength, ushort* color, int colorLength, ushort* size, int sizeLength);
        [DllImport("uxtheme")] public static extern int DrawThemeBackground(IntPtr theme, IntPtr dc, int part, int state, Rect* rect, Rect* clip);
        [DllImport("uxtheme")] public static extern int GetThemeBackgroundContentRect(IntPtr theme, IntPtr dc, int part, int state, Rect* bounds, Rect* content);
        [DllImport("uxtheme")] public static extern int GetThemeColor(IntPtr theme, int part, int state, int property, int* color);
        [DllImport("uxtheme")] public static extern int IsThemeBackgroundPartiallyTransparent(IntPtr theme, int part, int state);
        [DllImport("uxtheme")] public static extern int IsThemePartDefined(IntPtr theme, int part, int state);
        // Not implemented by the browser host: it needs the parent window's painting (lane C).
        [DllImport("uxtheme")] public static extern int DrawThemeParentBackground(IntPtr window, IntPtr dc, Rect* rect);
    }

    // Stage 384 (issue #329, lane D, decision 0125): uxtheme. Each kernel opens the BUTTON theme
    // class without a window (OpenThemeData(NULL, ...)), draws parts into a 32-bpp memory bitmap
    // and returns an FNV-1a hash of its pixels, alpha included, mixed with every HRESULT, rectangle
    // and flag. The browser host draws from the Windows-captured Aero snapshot and must match bit
    // for bit.
    public static unsafe class Kernels
    {
        const int PushButton = 1, RadioButton = 2, CheckBox = 3, GroupBox = 4;

        static long Mix(long hash, long value) => unchecked(hash * 1000003 + value);

        static IntPtr Open(string classList)
        {
            fixed (char* name = classList) return Theme.OpenThemeData(IntPtr.Zero, (ushort*)name);
        }

        // A canvas with a colour gradient and varying alpha, so blending shows in every channel.
        static IntPtr Backdrop(int width, int height)
        {
            IntPtr dc = Canvas.Open(width, height);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x += 4)
                {
                    IntPtr brush = Gdi.CreateSolidBrush((x * 5 & 0xff) | ((y * 9 & 0xff) << 8) | (((x + y) * 3 & 0xff) << 16));
                    Rect cell = new Rect { Left = x, Top = y, Right = x + 4, Bottom = y + 1 };
                    Gdi.FillRect(dc, &cell, brush);
                    Gdi.DeleteObject(brush);
                }
            return dc;
        }

        static long Draw(IntPtr theme, IntPtr dc, int part, int state, int left, int top, int width, int height)
        {
            Rect rect = new Rect { Left = left, Top = top, Right = left + width, Bottom = top + height };
            return Theme.DrawThemeBackground(theme, dc, part, state, &rect, null);
        }

        // Push buttons in all six states at sizes from WinForms' default 75x23 down to smaller than
        // the sizing margins, where the margins shrink.
        public static long PushButtons()
        {
            IntPtr dc = Backdrop(200, 130);
            IntPtr theme = Open("BUTTON");
            long result = theme == IntPtr.Zero ? -1 : 1;
            int[] widths = { 75, 40, 13, 120, 10, 5 }, heights = { 23, 30, 11, 17, 10, 4 };
            for (int state = 1; state <= 6; state++)
                for (int i = 0; i < widths.Length; i++)
                    result = Mix(result, Draw(theme, dc, PushButton, state, (i % 3) * 66 + state, (i / 3) * 62 + state * 4, widths[i], heights[i]));
            result = Mix(result, Theme.CloseThemeData(theme));
            return Mix(Canvas.Close(), result);
        }

        // Check boxes (20 states) and radio buttons (8) at their true size, centred in larger
        // rectangles and shrunk uniformly into smaller ones.
        public static long CheckAndRadioGlyphs()
        {
            IntPtr dc = Backdrop(220, 120);
            IntPtr theme = Open("Button");
            long result = 0;
            for (int state = 1; state <= 20; state++)
                result = Mix(result, Draw(theme, dc, CheckBox, state, (state - 1) * 11, 2, state % 3 == 0 ? 13 : 17, state % 2 == 0 ? 13 : 20));
            for (int state = 1; state <= 8; state++)
                result = Mix(result, Draw(theme, dc, RadioButton, state, (state - 1) * 18, 30, 13 + state % 3, 13));
            result = Mix(result, Draw(theme, dc, CheckBox, 5, 4, 60, 10, 10));
            result = Mix(result, Draw(theme, dc, CheckBox, 6, 20, 60, 13, 8));
            result = Mix(result, Draw(theme, dc, RadioButton, 3, 40, 60, 6, 6));
            result = Mix(result, Draw(theme, dc, RadioButton, 4, 60, 60, 12, 12));
            result = Mix(result, Draw(theme, dc, CheckBox, 1, 80, 60, 0, 13));     // empty: nothing drawn
            result = Mix(result, Theme.CloseThemeData(theme));
            return Mix(Canvas.Close(), result);
        }

        // Group box frames: a tiled, border-only part.
        public static long GroupBoxes()
        {
            IntPtr dc = Backdrop(160, 90);
            IntPtr theme = Open("BUTTON");
            long result = Draw(theme, dc, GroupBox, 1, 4, 4, 100, 60);
            result = Mix(result, Draw(theme, dc, GroupBox, 2, 110, 4, 40, 30));
            result = Mix(result, Draw(theme, dc, GroupBox, 1, 110, 40, 6, 7));
            result = Mix(result, Theme.CloseThemeData(theme));
            return Mix(Canvas.Close(), result);
        }

        // The clip-rectangle argument, the DC's clip region and its viewport origin.
        public static long ClippedAndOffset()
        {
            IntPtr dc = Backdrop(120, 60);
            IntPtr theme = Open("BUTTON");
            Rect rect = new Rect { Left = 4, Top = 4, Right = 79, Bottom = 27 };
            Rect clip = new Rect { Left = 10, Top = 0, Right = 50, Bottom = 20 };
            long result = Theme.DrawThemeBackground(theme, dc, PushButton, 2, &rect, &clip);
            Gdi.SetViewportOrgEx(dc, 30, 28, null);
            Gdi.IntersectClipRect(dc, 0, 0, 60, 18);
            Gdi.ExcludeClipRect(dc, 20, 5, 30, 10);
            result = Mix(result, Draw(theme, dc, PushButton, 3, 2, 2, 75, 23));
            result = Mix(result, Draw(theme, dc, CheckBox, 2, 64, 4, 13, 13));
            result = Mix(result, Theme.CloseThemeData(theme));
            return Mix(Canvas.Close(), result);
        }

        // Theme queries WinForms makes: part definitions, transparency, colours, content
        // rectangles, the application properties and the theme name.
        public static long Queries()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr theme = Open("NoSuchClass;BUTTON");
            long result = theme == IntPtr.Zero ? -1 : 1;
            result = Mix(result, Theme.GetThemeAppProperties());
            for (int part = 1; part <= 4; part++)
                for (int state = 0; state <= 6; state++)
                {
                    result = Mix(result, Theme.IsThemePartDefined(theme, part, state));
                    result = Mix(result, Theme.IsThemeBackgroundPartiallyTransparent(theme, part, state));
                    int color = -1;
                    foreach (int property in new[] { 3803, 3804, 3805, 3821, 3822, 3802, 3810 })
                    {
                        result = Mix(result, Theme.GetThemeColor(theme, part, state, property, &color));
                        result = Mix(result, color);
                    }
                    Rect bounds = new Rect { Left = 10, Top = 20, Right = 85, Bottom = 43 };
                    Rect content = new Rect();
                    result = Mix(result, Theme.GetThemeBackgroundContentRect(theme, dc, part, state, &bounds, &content));
                    result = Mix(Mix(Mix(Mix(result, content.Left), content.Top), content.Right), content.Bottom);
                }
            ushort* file = stackalloc ushort[260];
            ushort* scheme = stackalloc ushort[64];
            ushort* size = stackalloc ushort[64];
            result = Mix(result, Theme.GetCurrentThemeName(file, 260, scheme, 64, size, 64));
            for (int i = 0; i < 64 && file[i] != 0; i++) result = Mix(result, file[i]);
            for (int i = 0; i < 64 && scheme[i] != 0; i++) result = Mix(result, scheme[i]);
            for (int i = 0; i < 64 && size[i] != 0; i++) result = Mix(result, size[i]);
            result = Mix(result, Theme.GetCurrentThemeName(file, 10, null, 0, null, 0));
            result = Mix(result, Theme.CloseThemeData(theme));
            Gdi.DeleteDC(dc);
            return result;
        }

        // The theme at 150% (144 DPI), as a per-monitor-aware WinForms app opens it: check boxes and
        // radio buttons draw their larger 144-DPI glyph where it fits and fall back to the 96-DPI
        // glyph where it does not; push buttons and group boxes draw as at 96 DPI.
        public static long HighDpiParts()
        {
            IntPtr dc = Backdrop(240, 100);
            IntPtr theme;
            fixed (char* name = "BUTTON") theme = Theme.OpenThemeDataForDpi(IntPtr.Zero, (ushort*)name, 144);
            long result = theme == IntPtr.Zero ? -1 : 1;
            int[] sizes = { 20, 24, 19, 13, 16, 10 };
            for (int state = 1; state <= 20; state += 3)
                for (int i = 0; i < sizes.Length; i++)
                    result = Mix(result, Draw(theme, dc, CheckBox, state, i * 30 + 2, (state / 3) * 13 + 2, sizes[i], sizes[(i + 1) % sizes.Length]));
            for (int state = 1; state <= 8; state++)
                result = Mix(result, Draw(theme, dc, RadioButton, state, 190, state * 11 - 9, state % 2 == 0 ? 20 : 15, 21));
            result = Mix(result, Draw(theme, dc, PushButton, 2, 2, 70, 113, 26));
            result = Mix(result, Draw(theme, dc, GroupBox, 1, 120, 70, 60, 28));
            result = Mix(result, Theme.CloseThemeData(theme));
            return Mix(Canvas.Close(), result);
        }

        // IsAppThemed is TRUE once comctl32 is loaded inside a Common Controls 6 activation
        // context. The Windows oracle is a plain console process (FALSE); the browser launch models
        // EnableVisualStyles' context (TRUE), so verify.mjs states the browser value.
        public static long AppThemed() => Theme.IsAppThemed();

        // Not implemented by the browser host: a located EntryPointNotFoundException.
        public static long ParentBackground()
        {
            IntPtr dc = Canvas.Open(8, 8);
            Rect rect = new Rect { Left = 0, Top = 0, Right = 8, Bottom = 8 };
            long result;
            try { result = Theme.DrawThemeParentBackground(IntPtr.Zero, dc, &rect); }
            catch (DllNotFoundException) { result = -8; }
            catch (EntryPointNotFoundException) { result = -9; }
            Canvas.Close();
            return result;
        }
    }
}
