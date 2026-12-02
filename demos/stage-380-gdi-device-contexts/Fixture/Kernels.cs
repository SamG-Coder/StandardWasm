using System;

namespace GdiFixture
{
    // Stage 380 (issue #330, lane D of #329): the GDI device context model and object lifetime.
    // On the x86 CLR every call goes to the real gdi32/user32. In Wasm the same DLL calls the
    // browser host's gdi-host.mjs through typed native imports. Each kernel packs a few results
    // in decimal digits so a mismatch names the call that differed.
    public static unsafe class Kernels
    {
        const int ObjPen = 1, ObjBrush = 2, ObjDc = 3, ObjFont = 6, ObjBitmap = 7, ObjRegion = 8, ObjMemDc = 10;
        const int WhiteBrush = 0, BlackBrush = 4, NullBrush = 5, WhitePen = 6, BlackPen = 7, NullPen = 8,
            SystemFont = 13, DefaultGuiFont = 17, DcBrush = 18, DcPen = 19;
        const int RgnAnd = 1, RgnOr = 2, RgnXor = 3, RgnDiff = 4, RgnCopy = 5;

        static long D(long value) => value < 0 ? 9 : value; // one digit, 9 for negative results

        // A memory DC's types, its default objects and their stock identities.
        public static long DefaultObjects()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            long result = Gdi.GetObjectType(dc);
            result = result * 100 + Gdi.GetObjectType(Gdi.GetCurrentObject(dc, ObjPen));
            result = result * 100 + Gdi.GetObjectType(Gdi.GetCurrentObject(dc, ObjBrush));
            result = result * 100 + Gdi.GetObjectType(Gdi.GetCurrentObject(dc, ObjFont));
            result = result * 100 + Gdi.GetObjectType(Gdi.GetCurrentObject(dc, ObjBitmap));
            result = result * 10 + (Gdi.GetCurrentObject(dc, ObjPen) == Gdi.GetStockObject(BlackPen) ? 1 : 0);
            result = result * 10 + (Gdi.GetCurrentObject(dc, ObjBrush) == Gdi.GetStockObject(WhiteBrush) ? 1 : 0);
            result = result * 10 + (Gdi.GetCurrentObject(dc, ObjFont) == Gdi.GetStockObject(SystemFont) ? 1 : 0);
            result = result * 10 + (Gdi.GetStockObject(WhitePen) == Gdi.GetStockObject(WhitePen) ? 1 : 0);
            result = result * 10 + Gdi.DeleteDC(dc);
            return result;
        }

        // The default bitmap is the 1x1 monochrome stock bitmap; a selected 32-bpp bitmap replaces it.
        public static long DefaultBitmap()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            BitmapObject info = new BitmapObject();
            int size = Gdi.GetObject(Gdi.GetCurrentObject(dc, ObjBitmap), sizeof(BitmapObject), &info);
            long result = size * 10 + info.Type;
            result = result * 100 + info.Width;
            result = result * 100 + info.Height;
            result = result * 100 + info.WidthBytes;
            result = result * 100 + info.BitsPixel;
            IntPtr bitmap = Gdi.CreateBitmap(5, 3, 1, 32, null);
            IntPtr previous = Gdi.SelectObject(dc, bitmap);
            result = result * 10 + (previous == Gdi.GetCurrentObject(dc, ObjBitmap) ? 1 : 0);
            result = result * 10 + (bitmap == Gdi.GetCurrentObject(dc, ObjBitmap) ? 1 : 0);
            Gdi.GetObject(bitmap, sizeof(BitmapObject), &info);
            result = result * 100 + info.WidthBytes;
            result = result * 100 + info.BitsPixel;
            // A bitmap selected into a DC cannot be deleted, and cannot be selected into a second DC.
            result = result * 10 + Gdi.DeleteObject(bitmap);
            IntPtr other = Gdi.CreateCompatibleDC(IntPtr.Zero);
            result = result * 10 + (Gdi.SelectObject(other, bitmap) == IntPtr.Zero ? 1 : 0);
            Gdi.SelectObject(dc, previous);
            result = result * 10 + Gdi.DeleteObject(bitmap);
            result = result * 10 + Gdi.GetObjectType(bitmap);
            Gdi.DeleteDC(other);
            Gdi.DeleteDC(dc);
            return result;
        }

        // Pens and brushes: creation, GetObject round trips, selection and deletion while selected.
        public static long PenAndBrushObjects()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr pen = Gdi.CreatePen(0, 1, 0x00336699);
            LogPen logPen = new LogPen();
            long result = Gdi.GetObject(pen, sizeof(LogPen), &logPen);
            result = result * 10 + logPen.Style;
            result = result * 10 + logPen.Width;
            result = result * 100000000 + logPen.Color;
            IntPtr brush = Gdi.CreateSolidBrush(0x00102030);
            LogBrush logBrush = new LogBrush();
            result = result * 100 + Gdi.GetObject(brush, sizeof(LogBrush), &logBrush);
            result = result * 10 + logBrush.Style;
            IntPtr oldPen = Gdi.SelectObject(dc, pen);
            IntPtr oldBrush = Gdi.SelectObject(dc, brush);
            result = result * 10 + (oldPen == Gdi.GetStockObject(BlackPen) ? 1 : 0);
            result = result * 10 + (oldBrush == Gdi.GetStockObject(WhiteBrush) ? 1 : 0);
            // Deleting a selected pen or brush succeeds; the DC keeps drawing with it until
            // it is deselected (the object stays a pen/brush until then).
            result = result * 10 + Gdi.DeleteObject(pen);
            result = result * 10 + Gdi.GetObjectType(pen);
            result = result * 10 + (Gdi.SelectObject(dc, oldPen) == pen ? 1 : 0);
            result = result * 10 + Gdi.GetObjectType(pen);
            result = result * 10 + Gdi.DeleteObject(brush);
            Gdi.SelectObject(dc, oldBrush);
            result = result * 10 + Gdi.GetObjectType(brush);
            // Stock objects ignore deletion.
            result = result * 10 + Gdi.DeleteObject(Gdi.GetStockObject(BlackPen));
            result = result * 10 + Gdi.GetObjectType(Gdi.GetStockObject(BlackPen));
            Gdi.DeleteDC(dc);
            return result;
        }

        // LOGPEN/LOGBRUSH-based creation, a null pen and brush, and the DC pen/brush colors.
        public static long IndirectAndDcObjects()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            LogPen logPen = new LogPen { Style = 5, Width = 0, Color = 0x123456 };
            IntPtr pen = Gdi.CreatePenIndirect(&logPen);
            LogBrush logBrush = new LogBrush { Style = 1, Color = 0x654321 };
            IntPtr brush = Gdi.CreateBrushIndirect(&logBrush);
            long result = Gdi.GetObjectType(pen);
            result = result * 10 + Gdi.GetObjectType(brush);
            result = result * 100000000 + Gdi.GetDCBrushColor(dc);
            result = result * 100000000 + Gdi.GetDCPenColor(dc);
            Gdi.SetDCBrushColor(dc, 0x00abcdef);
            result = result * 100000000 + Gdi.SetDCPenColor(dc, 0x00fedcba);
            result = result * 10 + (Gdi.GetDCBrushColor(dc) == 0x00abcdef ? 1 : 0);
            result = result * 10 + (Gdi.GetDCPenColor(dc) == 0x00fedcba ? 1 : 0);
            Gdi.DeleteObject(pen);
            Gdi.DeleteObject(brush);
            Gdi.DeleteDC(dc);
            return result;
        }

        // System colors and system color brushes: stable handles that ignore deletion.
        public static long SystemColorBrushes()
        {
            long result = 0;
            for (int index = 0; index <= 30; index += 5)
            {
                IntPtr brush = Gdi.GetSysColorBrush(index);
                LogBrush logBrush = new LogBrush();
                Gdi.GetObject(brush, sizeof(LogBrush), &logBrush);
                result = unchecked(result * 31 + (logBrush.Color == Gdi.GetSysColor(index) ? 1 : 0));
                result = unchecked(result * 31 + (brush == Gdi.GetSysColorBrush(index) ? 1 : 0));
                result = unchecked(result * 31 + Gdi.DeleteObject(brush));
                result = unchecked(result * 31 + Gdi.GetObjectType(brush));
            }
            return result;
        }

        public static long SystemColors()
        {
            long result = 0;
            for (int index = 0; index <= 30; index++) result = unchecked(result * 16777619 + Gdi.GetSysColor(index));
            return result;
        }

        // SaveDC/RestoreDC levels, relative and absolute restores, and the state they restore.
        public static long SaveAndRestore()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr pen = Gdi.CreatePen(0, 1, 0xff);
            long result = Gdi.SaveDC(dc);
            Gdi.SelectObject(dc, pen);
            Gdi.SetTextColor(dc, 0x0000ff00);
            Gdi.SetBkMode(dc, 1);
            Gdi.SetROP2(dc, 7);
            Gdi.SetViewportOrgEx(dc, 3, 4, null);
            result = result * 10 + Gdi.SaveDC(dc);
            Gdi.SetTextColor(dc, 0x00ff0000);
            Gdi.SetWindowOrgEx(dc, -2, -1, null);
            result = result * 10 + Gdi.SaveDC(dc);
            result = result * 10 + Gdi.RestoreDC(dc, -1);
            result = result * 100000000 + Gdi.GetTextColor(dc);
            result = result * 10 + Gdi.RestoreDC(dc, 2);
            result = result * 100000000 + Gdi.GetTextColor(dc);
            Point origin = new Point();
            Gdi.GetWindowOrgEx(dc, &origin);
            result = result * 10 + origin.X + 5;
            result = result * 10 + (Gdi.GetCurrentObject(dc, ObjPen) == pen ? 1 : 0);
            result = result * 10 + Gdi.GetROP2(dc) % 10;
            // Level 2 was consumed by the restore; restoring it again fails.
            result = result * 10 + Gdi.RestoreDC(dc, 2);
            result = result * 10 + Gdi.RestoreDC(dc, 1);
            result = result * 10 + (Gdi.GetCurrentObject(dc, ObjPen) == Gdi.GetStockObject(BlackPen) ? 1 : 0);
            result = result * 10 + Gdi.GetBkMode(dc);
            result = result * 10 + Gdi.GetROP2(dc) % 10;
            Gdi.GetViewportOrgEx(dc, &origin);
            result = result * 10 + origin.X;
            result = result * 10 + Gdi.RestoreDC(dc, -1);
            result = result * 10 + Gdi.RestoreDC(dc, 0);
            result = result * 10 + Gdi.DeleteObject(pen);
            Gdi.DeleteDC(dc);
            return result;
        }

        // Viewport and window origins, their previous values, and the MM_TEXT/GM_COMPATIBLE defaults.
        public static long Origins()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            Point previous = new Point();
            long result = Gdi.GetMapMode(dc);
            result = result * 10 + Gdi.GetGraphicsMode(dc);
            Gdi.SetViewportOrgEx(dc, 7, 8, &previous);
            result = result * 100 + previous.X * 10 + previous.Y;
            Gdi.OffsetViewportOrgEx(dc, 2, -3, &previous);
            result = result * 100 + previous.X * 10 + previous.Y;
            Gdi.SetWindowOrgEx(dc, -4, 6, &previous);
            Gdi.OffsetWindowOrgEx(dc, 1, 1, &previous);
            result = result * 100 + (previous.X + 5) * 10 + previous.Y;
            Point origin = new Point();
            Gdi.GetViewportOrgEx(dc, &origin);
            result = result * 100 + origin.X * 10 + origin.Y;
            Gdi.GetWindowOrgEx(dc, &origin);
            result = result * 100 + (origin.X + 5) * 10 + origin.Y;
            Gdi.SetBrushOrgEx(dc, 3, 2, &previous);
            Gdi.GetBrushOrgEx(dc, &origin);
            result = result * 100 + origin.X * 10 + origin.Y;
            Gdi.MoveToEx(dc, 9, 4, &previous);
            result = result * 100 + previous.X * 10 + previous.Y;
            Gdi.GetCurrentPositionEx(dc, &origin);
            result = result * 100 + origin.X * 10 + origin.Y;
            Gdi.DeleteDC(dc);
            return result;
        }

        static long Box(IntPtr region)
        {
            Rect box = new Rect();
            int kind = Gdi.GetRgnBox(region, &box);
            return (((kind * 100L + box.Left + 50) * 100 + box.Top + 50) * 100 + box.Right + 50) * 100 + box.Bottom + 50;
        }

        // Region algebra: CombineRgn modes, complexity results, boxes, hit tests and equality.
        public static long RegionAlgebra()
        {
            IntPtr a = Gdi.CreateRectRgn(0, 0, 10, 10);
            Rect r = new Rect { Left = 5, Top = 5, Right = 15, Bottom = 15 };
            IntPtr b = Gdi.CreateRectRgnIndirect(&r);
            IntPtr c = Gdi.CreateRectRgn(0, 0, 0, 0);
            long result = Gdi.CombineRgn(c, a, b, RgnAnd);
            result = result * 10000000000 + Box(c);
            result = unchecked(result * 10 + Gdi.CombineRgn(c, a, b, RgnOr));
            result = unchecked(result * 10000000000 + Box(c));
            result = unchecked(result * 10 + Gdi.PtInRegion(c, 12, 2) * 2 + Gdi.PtInRegion(c, 12, 12));
            IntPtr d = Gdi.CreateRectRgn(0, 0, 0, 0);
            result = unchecked(result * 10 + Gdi.CombineRgn(d, a, b, RgnXor));
            result = unchecked(result * 10 + Gdi.PtInRegion(d, 7, 7) * 2 + Gdi.PtInRegion(d, 2, 2));
            result = unchecked(result * 10 + Gdi.CombineRgn(d, a, b, RgnDiff));
            result = unchecked(result * 10 + Gdi.CombineRgn(d, a, a, RgnDiff));
            result = unchecked(result * 10000000000 + Box(d));
            result = unchecked(result * 10 + Gdi.CombineRgn(d, b, IntPtr.Zero, RgnCopy));
            result = unchecked(result * 10 + Gdi.EqualRgn(d, b));
            result = unchecked(result * 10 + Gdi.OffsetRgn(d, -5, -5));
            result = unchecked(result * 10 + Gdi.EqualRgn(d, a));
            Rect probe = new Rect { Left = 9, Top = 9, Right = 20, Bottom = 20 };
            result = unchecked(result * 10 + Gdi.RectInRegion(d, &probe));
            result = unchecked(result * 10 + Gdi.SetRectRgn(d, 4, 4, 2, 2));
            result = unchecked(result * 10000000000 + Box(d));
            Gdi.DeleteObject(a); Gdi.DeleteObject(b); Gdi.DeleteObject(c); Gdi.DeleteObject(d);
            return result;
        }

        static long ClipBox(IntPtr dc)
        {
            Rect box = new Rect();
            int kind = Gdi.GetClipBox(dc, &box);
            return (((kind * 100L + box.Left + 50) * 100 + box.Top + 50) * 100 + box.Right + 50) * 100 + box.Bottom + 50;
        }

        // Clipping in device coordinates: the default clip is the bitmap, IntersectClipRect and
        // ExcludeClipRect take logical coordinates, and SelectClipRgn copies a device region.
        public static long Clipping()
        {
            IntPtr dc = Canvas.Open(20, 16);
            IntPtr region = Gdi.CreateRectRgn(0, 0, 0, 0);
            long result = Gdi.GetClipRgn(dc, region);
            result = result * 10000000000 + ClipBox(dc);
            Gdi.SetViewportOrgEx(dc, 2, 3, null);
            result = result * 10 + Gdi.IntersectClipRect(dc, 1, 1, 12, 9);
            result = unchecked(result * 10000000000 + ClipBox(dc));
            result = unchecked(result * 10 + Gdi.GetClipRgn(dc, region));
            result = unchecked(result * 10000000000 + Box(region));
            result = unchecked(result * 10 + Gdi.ExcludeClipRect(dc, 4, 4, 6, 6));
            result = unchecked(result * 10 + Gdi.PtVisible(dc, 4, 4) * 2 + Gdi.PtVisible(dc, 3, 4));
            result = unchecked(result * 10 + Gdi.OffsetClipRgn(dc, 1, 0));
            result = unchecked(result * 10000000000 + ClipBox(dc));
            IntPtr selected = Gdi.CreateRectRgn(2, 2, 8, 8);
            result = unchecked(result * 10 + Gdi.SelectClipRgn(dc, selected));
            Gdi.OffsetRgn(selected, 5, 5); // the DC keeps its own copy
            result = unchecked(result * 10000000000 + ClipBox(dc));
            result = unchecked(result * 10 + Gdi.ExtSelectClipRgn(dc, selected, RgnOr));
            result = unchecked(result * 10000000000 + ClipBox(dc));
            result = unchecked(result * 10 + Gdi.SelectClipRgn(dc, IntPtr.Zero));
            result = unchecked(result * 10000000000 + ClipBox(dc));
            Gdi.DeleteObject(selected);
            Gdi.DeleteObject(region);
            Canvas.Close();
            return result;
        }

        // Fonts: the stock fonts' types and a LOGFONTW round trip through CreateFontIndirectW.
        public static long FontObjects()
        {
            LogFont logFont = new LogFont();
            logFont.Height = -12;
            logFont.Weight = 700;
            logFont.Italic = 1;
            logFont.CharSet = 1;
            string face = "Segoe UI";
            for (int i = 0; i < face.Length; i++) logFont.FaceName[i] = face[i];
            IntPtr font = Gdi.CreateFontIndirectW(&logFont);
            long result = Gdi.GetObjectType(font);
            result = result * 10 + Gdi.GetObjectType(Gdi.GetStockObject(DefaultGuiFont));
            LogFont back = new LogFont();
            result = result * 100 + Gdi.GetObject(font, sizeof(LogFont), &back);
            result = result * 100 + (back.Height + 50);
            result = result * 1000 + back.Weight / 10;
            result = result * 10 + back.Italic;
            result = result * 10 + back.CharSet;
            long name = 0;
            for (int i = 0; i < 32; i++) name = unchecked(name * 31 + back.FaceName[i]);
            result = unchecked(result * 1000 + (name & 0x3ff) % 1000);
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr previous = Gdi.SelectObject(dc, font);
            result = result * 10 + (previous == Gdi.GetStockObject(SystemFont) ? 1 : 0);
            ushort* actual = stackalloc ushort[40];
            result = result * 100 + Gdi.GetTextFaceW(dc, 40, actual);
            result = result * 10 + (actual[0] == 'S' && actual[6] == 'U' ? 1 : 0);
            Gdi.SelectObject(dc, previous);
            result = result * 10 + Gdi.DeleteObject(font);
            Gdi.DeleteDC(dc);
            return result;
        }

        // Device capabilities of a memory DC.
        public static long MemoryDeviceCaps()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            long result = Gdi.GetDeviceCaps(dc, 12);          // BITSPIXEL of the screen-compatible DC
            result = result * 10 + Gdi.GetDeviceCaps(dc, 14); // PLANES
            result = result * 1000 + Gdi.GetDeviceCaps(dc, 88); // LOGPIXELSX
            result = result * 1000 + Gdi.GetDeviceCaps(dc, 90); // LOGPIXELSY
            result = result * 100 + Gdi.GetDeviceCaps(dc, 2);   // TECHNOLOGY: DT_RASDISPLAY
            Gdi.DeleteDC(dc);
            return result;
        }

        // Handle errors: null and deleted handles report failure instead of trapping.
        public static long StaleHandles()
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr brush = Gdi.CreateSolidBrush(0);
            Gdi.DeleteObject(brush);
            long result = Gdi.GetObjectType(brush);
            result = result * 10 + (Gdi.SelectObject(dc, brush) == IntPtr.Zero ? 1 : 0);
            result = result * 10 + Gdi.DeleteObject(brush);
            result = result * 10 + Gdi.DeleteDC(dc);
            result = result * 10 + Gdi.DeleteDC(dc);
            result = result * 10 + Gdi.SaveDC(dc);
            result = result * 10 + Gdi.GetObjectType(dc);
            result = result * 10 + Gdi.GetObjectType(IntPtr.Zero);
            result = result * 10 + (Gdi.SelectObject(IntPtr.Zero, Gdi.GetStockObject(BlackPen)) == IntPtr.Zero ? 1 : 0);
            return result;
        }

        // An entry the host does not implement in this milestone. The CLR draws an ellipse and
        // returns 1. The browser host raises EntryPointNotFoundException, whose message names
        // the entry and DLL ("Unable to find an entry point named 'Ellipse' in DLL 'gdi32'.").
        public static long UnimplementedEntry()
        {
            IntPtr dc = Canvas.Open(4, 4);
            long result;
            try { result = Gdi.Ellipse(dc, 0, 0, 4, 4); }
            catch (EntryPointNotFoundException e) { result = -e.Message.Length; }
            Canvas.Close();
            return result;
        }
    }
}
