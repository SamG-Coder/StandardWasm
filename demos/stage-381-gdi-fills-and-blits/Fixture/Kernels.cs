using System;

namespace GdiFixture
{
    // Stage 381 (issue #330, lane D of #329): GDI fills, blits, lines and pixels. Each kernel
    // draws into a 32-bpp memory bitmap, then returns an FNV-1a hash of its GetDIBits pixels mixed
    // with the calls' return values. The browser host must match Windows bit for bit.
    public static unsafe class Kernels
    {
        const int Patcopy = 0x00F00021, Patinvert = 0x005A0049, Dstinvert = 0x00550009, Blackness = 0x00000042,
            Whiteness = 0x00FF0062, Srccopy = 0x00CC0020, Srcpaint = 0x00EE0086, Srcand = 0x008800C6,
            Srcinvert = 0x00660046, Notsrccopy = 0x00330008, Mergecopy = 0x00C000CA, Srcerase = 0x00440328;
        const int NullBrush = 5, NullPen = 8, DcBrush = 18, DcPen = 19, BlackPen = 7, WhitePen = 6, GrayBrush = 2;

        static long Mix(long hash, long value) => unchecked(hash * 1000003 + value);

        static int Fill(IntPtr dc, int left, int top, int right, int bottom, IntPtr brush)
        {
            Rect rect = new Rect { Left = left, Top = top, Right = right, Bottom = bottom };
            return Gdi.FillRect(dc, &rect, brush);
        }

        // A source pattern: a 12x10 bitmap with distinct colors in each quadrant and a diagonal.
        static IntPtr PatternSource(IntPtr[] keep)
        {
            IntPtr dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr bitmap = Gdi.CreateBitmap(12, 10, 1, 32, null);
            keep[0] = Gdi.SelectObject(dc, bitmap);
            keep[1] = bitmap;
            IntPtr red = Gdi.CreateSolidBrush(0x0000ff), green = Gdi.CreateSolidBrush(0x00ff00),
                blue = Gdi.CreateSolidBrush(0xff0000), mixed = Gdi.CreateSolidBrush(0x5a3c96);
            Fill(dc, 0, 0, 6, 5, red); Fill(dc, 6, 0, 12, 5, green); Fill(dc, 0, 5, 6, 10, blue); Fill(dc, 6, 5, 12, 10, mixed);
            for (int i = 0; i < 10; i++) Gdi.SetPixel(dc, i, i, 0xffffff);
            Gdi.DeleteObject(red); Gdi.DeleteObject(green); Gdi.DeleteObject(blue); Gdi.DeleteObject(mixed);
            return dc;
        }

        static void ClosePattern(IntPtr dc, IntPtr[] keep)
        {
            Gdi.SelectObject(dc, keep[0]);
            Gdi.DeleteObject(keep[1]);
            Gdi.DeleteDC(dc);
        }

        public static long FillRects()
        {
            IntPtr dc = Canvas.Open(24, 16);
            IntPtr brush = Gdi.CreateSolidBrush(0x00336699);
            long result = Fill(dc, 1, 1, 10, 7, brush);
            result = Mix(result, Fill(dc, 8, 4, 30, 20, Gdi.GetSysColorBrush(15)));    // past the bitmap
            result = Mix(result, Fill(dc, 2, 9, 7, 14, (IntPtr)(13 + 1)));            // COLOR_HIGHLIGHT + 1
            result = Mix(result, Fill(dc, 12, 1, 20, 3, Gdi.GetStockObject(GrayBrush)));
            result = Mix(result, Fill(dc, 15, 10, 11, 14, brush));                       // inverted: nothing
            result = Mix(result, Fill(dc, 0, 0, 24, 16, Gdi.GetStockObject(NullBrush)));
            Gdi.SetROP2(dc, 7);                                                          // FillRect ignores ROP2
            Gdi.SetViewportOrgEx(dc, 3, 2, null);
            result = Mix(result, Fill(dc, 15, 9, 19, 12, brush));
            Gdi.DeleteObject(brush);
            return Mix(Canvas.Close(), result);
        }

        public static long PatBltRops()
        {
            IntPtr dc = Canvas.Open(24, 16);
            IntPtr brush = Gdi.CreateSolidBrush(0x00a05030);
            IntPtr previous = Gdi.SelectObject(dc, brush);
            long result = Gdi.PatBlt(dc, 0, 0, 24, 16, Whiteness);
            result = Mix(result, Gdi.PatBlt(dc, 2, 2, 10, 6, Patcopy));
            result = Mix(result, Gdi.PatBlt(dc, 6, 4, 10, 8, Patinvert));
            result = Mix(result, Gdi.PatBlt(dc, 4, 10, 16, 4, Dstinvert));
            result = Mix(result, Gdi.PatBlt(dc, 20, 14, -6, -3, Blackness));
            result = Mix(result, Gdi.PatBlt(dc, 1, 1, 3, 3, Srccopy));                   // needs a source: fails
            result = Mix(result, Gdi.PatBlt(dc, 18, 1, 5, 5, 0x00A000C9));               // DPa
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(brush);
            return Mix(Canvas.Close(), result);
        }

        public static long BitBltRops()
        {
            IntPtr[] keep = new IntPtr[2];
            IntPtr source = PatternSource(keep);
            IntPtr dc = Canvas.Open(32, 24);
            IntPtr brush = Gdi.CreateSolidBrush(0x00c08040);
            IntPtr previous = Gdi.SelectObject(dc, brush);
            Gdi.PatBlt(dc, 0, 0, 32, 24, 0x00FF0062);
            Fill(dc, 0, 12, 32, 24, Gdi.GetSysColorBrush(13));
            long result = Gdi.BitBlt(dc, 1, 1, 12, 10, source, 0, 0, Srccopy);
            result = Mix(result, Gdi.BitBlt(dc, 14, 1, 8, 8, source, 3, 2, Srcpaint));
            result = Mix(result, Gdi.BitBlt(dc, 20, 4, 12, 10, source, 0, 0, Srcand));
            result = Mix(result, Gdi.BitBlt(dc, 2, 12, 12, 10, source, 0, 0, Srcinvert));
            result = Mix(result, Gdi.BitBlt(dc, 15, 13, 6, 6, source, 4, 4, Notsrccopy));
            result = Mix(result, Gdi.BitBlt(dc, 22, 14, 10, 10, source, 2, 0, Mergecopy));
            result = Mix(result, Gdi.BitBlt(dc, 8, 18, 6, 6, source, 0, 0, Srcerase));
            result = Mix(result, Gdi.BitBlt(dc, 0, 0, 4, 4, IntPtr.Zero, 0, 0, Dstinvert)); // no source needed
            Gdi.SelectObject(dc, previous);
            Gdi.DeleteObject(brush);
            ClosePattern(source, keep);
            return Mix(Canvas.Close(), result);
        }

        // Overlapping copies within one bitmap behave like memmove, source pixels outside the
        // source bitmap leave the destination untouched, and the destination clip applies.
        public static long BitBltOverlapAndClip()
        {
            IntPtr[] keep = new IntPtr[2];
            IntPtr source = PatternSource(keep);
            IntPtr dc = Canvas.Open(32, 24);
            Gdi.PatBlt(dc, 0, 0, 32, 24, Whiteness);
            long result = Gdi.BitBlt(dc, 0, 0, 12, 10, source, 0, 0, Srccopy);
            result = Mix(result, Gdi.BitBlt(dc, 3, 2, 12, 10, dc, 0, 0, Srccopy));      // overlap down-right
            result = Mix(result, Gdi.BitBlt(dc, 0, 0, 10, 8, dc, 2, 1, Srccopy));       // overlap up-left
            result = Mix(result, Gdi.BitBlt(dc, 16, 2, 12, 12, source, -3, -2, Srccopy)); // partly outside the source
            Gdi.IntersectClipRect(dc, 18, 14, 28, 22);
            result = Mix(result, Gdi.BitBlt(dc, 14, 12, 12, 10, source, 0, 0, Notsrccopy));
            Gdi.SetViewportOrgEx(dc, 5, 1, null);
            result = Mix(result, Gdi.BitBlt(dc, 20, 16, 6, 6, source, 6, 0, Srccopy));
            ClosePattern(source, keep);
            return Mix(Canvas.Close(), result);
        }

        public static long StretchBltEnlarge()
        {
            IntPtr[] keep = new IntPtr[2];
            IntPtr source = PatternSource(keep);
            IntPtr dc = Canvas.Open(40, 32);
            Gdi.PatBlt(dc, 0, 0, 40, 32, Whiteness);
            long result = Gdi.GetStretchBltMode(dc);
            result = Mix(result, Gdi.StretchBlt(dc, 0, 0, 24, 20, source, 0, 0, 12, 10, Srccopy));
            result = Mix(result, Gdi.StretchBlt(dc, 24, 0, 15, 10, source, 4, 3, 5, 5, Srccopy));
            result = Mix(result, Gdi.StretchBlt(dc, 26, 12, 12, 12, source, 0, 0, 4, 6, Notsrccopy));
            result = Mix(result, Gdi.StretchBlt(dc, 2, 22, 8, 8, source, 5, 5, 8, 8, Srccopy));  // same size
            ClosePattern(source, keep);
            return Mix(Canvas.Close(), result);
        }

        public static long Rectangles()
        {
            IntPtr dc = Canvas.Open(32, 24);
            Gdi.PatBlt(dc, 0, 0, 32, 24, Whiteness);
            IntPtr pen = Gdi.CreatePen(0, 1, 0x000080ff);
            IntPtr brush = Gdi.CreateSolidBrush(0x0040c040);
            IntPtr oldPen = Gdi.SelectObject(dc, pen), oldBrush = Gdi.SelectObject(dc, brush);
            long result = Gdi.Rectangle(dc, 1, 1, 9, 7);
            result = Mix(result, Gdi.Rectangle(dc, 20, 10, 11, 2));                      // inverted corners
            result = Mix(result, Gdi.Rectangle(dc, 2, 9, 3, 10));                        // 1x1
            result = Mix(result, Gdi.Rectangle(dc, 5, 9, 7, 15));                        // 2 wide
            Gdi.SelectObject(dc, Gdi.GetStockObject(NullPen));
            result = Mix(result, Gdi.Rectangle(dc, 9, 12, 17, 20));                      // brush only
            Gdi.SelectObject(dc, pen);
            Gdi.SelectObject(dc, Gdi.GetStockObject(NullBrush));
            result = Mix(result, Gdi.Rectangle(dc, 18, 12, 30, 22));                     // pen only
            Gdi.SelectObject(dc, brush);
            Gdi.SetROP2(dc, 7);                                                          // R2_XORPEN
            result = Mix(result, Gdi.Rectangle(dc, 14, 4, 26, 16));
            Gdi.SetROP2(dc, 6);                                                          // R2_NOT
            result = Mix(result, Gdi.Rectangle(dc, 3, 16, 12, 23));
            Gdi.SetROP2(dc, 13);
            Gdi.SetWindowOrgEx(dc, -4, -1, null);
            result = Mix(result, Gdi.Rectangle(dc, 24, 0, 28, 5));                       // shifted by the origin
            Gdi.SelectObject(dc, oldPen); Gdi.SelectObject(dc, oldBrush);
            Gdi.DeleteObject(pen); Gdi.DeleteObject(brush);
            return Mix(Canvas.Close(), result);
        }

        // Cosmetic lines in every octant and both directions, which tests GDI's tie-breaking.
        public static long LineFan()
        {
            IntPtr dc = Canvas.Open(41, 41);
            Gdi.PatBlt(dc, 0, 0, 41, 41, Whiteness);
            IntPtr pen = Gdi.CreatePen(0, 0, 0x00000000);
            IntPtr old = Gdi.SelectObject(dc, pen);
            long result = 0;
            for (int i = -20; i <= 20; i += 3)
            {
                Gdi.MoveToEx(dc, 20, 20, null);
                result = Mix(result, Gdi.LineTo(dc, 20 + i, 0));
                Gdi.MoveToEx(dc, 20, 20, null);
                Gdi.LineTo(dc, 40, 20 + i);
                Gdi.MoveToEx(dc, 20 + i, 40, null);   // reversed direction toward the center
                Gdi.LineTo(dc, 20, 20);
                Gdi.MoveToEx(dc, 0, 20 - i, null);
                Gdi.LineTo(dc, 20, 20);
            }
            Point position = new Point();
            Gdi.GetCurrentPositionEx(dc, &position);
            result = Mix(result, position.X * 100 + position.Y);
            Gdi.SelectObject(dc, old);
            Gdi.DeleteObject(pen);
            return Mix(Canvas.Close(), result);
        }

        // Exact half-way ties: slopes 1/2, 2/1, 3/2 in every direction, drawn with XOR so any pixel
        // a line visits twice shows.
        public static long LineTies()
        {
            IntPtr dc = Canvas.Open(48, 48);
            Gdi.SetROP2(dc, 7);
            IntPtr old = Gdi.SelectObject(dc, Gdi.GetStockObject(WhitePen));
            long result = 0;
            int[] dx = { 2, 4, 6, 1, 3, 2, 5 };
            int[] dy = { 1, 2, 3, 2, 2, 3, 2 };
            for (int k = 0; k < dx.Length; k++)
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        int x0 = 24 + sx * k, y0 = 24 + sy * k;
                        Gdi.MoveToEx(dc, x0, y0, null);
                        result = Mix(result, Gdi.LineTo(dc, x0 + sx * dx[k] * 3, y0 + sy * dy[k] * 3));
                        Gdi.MoveToEx(dc, x0 + 1, y0, null);
                        Gdi.LineTo(dc, x0 + 1 - sy * dy[k] * 3, y0 + sx * dx[k] * 3);
                    }
            Gdi.SelectObject(dc, old);
            return Mix(Canvas.Close(), result);
        }

        public static long Polylines()
        {
            IntPtr dc = Canvas.Open(32, 32);
            Gdi.PatBlt(dc, 0, 0, 32, 32, Whiteness);
            IntPtr pen = Gdi.CreatePen(0, 1, 0x00204080);
            IntPtr old = Gdi.SelectObject(dc, pen);
            Point* points = stackalloc Point[6];
            points[0] = new Point { X = 2, Y = 2 }; points[1] = new Point { X = 28, Y = 6 }; points[2] = new Point { X = 6, Y = 28 };
            points[3] = new Point { X = 16, Y = 1 }; points[4] = new Point { X = 30, Y = 30 }; points[5] = new Point { X = 2, Y = 2 };
            long result = Gdi.Polyline(dc, points, 6);
            Gdi.SetROP2(dc, 7);
            Gdi.SetViewportOrgEx(dc, 1, 0, null);
            result = Mix(result, Gdi.Polyline(dc, points, 6));                          // XOR: joints drawn once
            result = Mix(result, Gdi.Polyline(dc, points, 1));                          // too few points
            Point position = new Point();
            Gdi.GetCurrentPositionEx(dc, &position);
            result = Mix(result, position.X * 100 + position.Y);                          // Polyline keeps it
            Gdi.SelectObject(dc, old);
            Gdi.DeleteObject(pen);
            return Mix(Canvas.Close(), result);
        }

        public static long FrameRects()
        {
            IntPtr dc = Canvas.Open(24, 16);
            Gdi.PatBlt(dc, 0, 0, 24, 16, Whiteness);
            IntPtr brush = Gdi.CreateSolidBrush(0x00804020);
            Rect rect = new Rect { Left = 1, Top = 1, Right = 10, Bottom = 8 };
            long result = Gdi.FrameRect(dc, &rect, brush);
            rect = new Rect { Left = 12, Top = 2, Right = 13, Bottom = 9 };               // one pixel wide
            result = Mix(result, Gdi.FrameRect(dc, &rect, brush));
            rect = new Rect { Left = 15, Top = 3, Right = 22, Bottom = 4 };               // one pixel high
            result = Mix(result, Gdi.FrameRect(dc, &rect, Gdi.GetSysColorBrush(16)));
            rect = new Rect { Left = 20, Top = 12, Right = 14, Bottom = 10 };             // inverted: nothing
            result = Mix(result, Gdi.FrameRect(dc, &rect, brush));
            Gdi.SetROP2(dc, 7);
            rect = new Rect { Left = 2, Top = 9, Right = 9, Bottom = 15 };
            result = Mix(result, Gdi.FrameRect(dc, &rect, brush));
            Gdi.DeleteObject(brush);
            return Mix(Canvas.Close(), result);
        }

        public static long Pixels()
        {
            IntPtr dc = Canvas.Open(8, 8);
            long result = Gdi.SetPixel(dc, 1, 1, 0x00123456);
            result = Mix(result, Gdi.SetPixel(dc, 2, 1, 0x02654321));                    // PALETTERGB
            result = Mix(result, Gdi.GetPixel(dc, 1, 1));
            result = Mix(result, Gdi.GetPixel(dc, 2, 1));
            result = Mix(result, Gdi.GetPixel(dc, 7, 7));
            result = Mix(result, Gdi.GetPixel(dc, 8, 1));                                 // outside the bitmap
            result = Mix(result, Gdi.SetPixel(dc, -1, 0, 0xffffff));
            Gdi.IntersectClipRect(dc, 0, 0, 4, 4);
            result = Mix(result, Gdi.GetPixel(dc, 5, 5));                                 // outside the clip
            result = Mix(result, Gdi.SetPixel(dc, 5, 5, 0xffffff));
            Gdi.SetViewportOrgEx(dc, 1, 1, null);
            result = Mix(result, Gdi.SetPixel(dc, 0, 2, 0x00abcdef));
            result = Mix(result, Gdi.GetPixel(dc, 0, 2));
            return Mix(Canvas.Close(), result);
        }

        // Drawing through a complex clip region: two rectangles combined with XOR.
        public static long ComplexClip()
        {
            IntPtr dc = Canvas.Open(32, 24);
            Gdi.PatBlt(dc, 0, 0, 32, 24, Whiteness);
            IntPtr a = Gdi.CreateRectRgn(2, 2, 20, 16), b = Gdi.CreateRectRgn(10, 8, 30, 22);
            IntPtr clip = Gdi.CreateRectRgn(0, 0, 0, 0);
            Gdi.CombineRgn(clip, a, b, 3);
            long result = Gdi.SelectClipRgn(dc, clip);
            IntPtr brush = Gdi.CreateSolidBrush(0x00ff8000);
            result = Mix(result, Fill(dc, 0, 0, 32, 24, brush));
            IntPtr old = Gdi.SelectObject(dc, Gdi.GetStockObject(BlackPen));
            for (int y = 0; y < 24; y += 3) { Gdi.MoveToEx(dc, 0, y, null); Gdi.LineTo(dc, 32, y + 7); }
            Gdi.SelectObject(dc, Gdi.GetSysColorBrush(2));
            result = Mix(result, Gdi.Rectangle(dc, 6, 4, 26, 20));
            Gdi.ExcludeClipRect(dc, 12, 10, 16, 14);
            result = Mix(result, Gdi.PatBlt(dc, 0, 0, 32, 24, Dstinvert));
            Gdi.SelectObject(dc, old);
            Gdi.SelectObject(dc, Gdi.GetStockObject(0));
            Gdi.DeleteObject(brush); Gdi.DeleteObject(a); Gdi.DeleteObject(b); Gdi.DeleteObject(clip);
            return Mix(Canvas.Close(), result);
        }

        // DC_BRUSH and DC_PEN draw with the DC's colors at drawing time.
        public static long DcBrushAndPen()
        {
            IntPtr dc = Canvas.Open(16, 16);
            Gdi.SelectObject(dc, Gdi.GetStockObject(DcBrush));
            Gdi.SelectObject(dc, Gdi.GetStockObject(DcPen));
            Gdi.SetDCBrushColor(dc, 0x0000c0c0);
            Gdi.SetDCPenColor(dc, 0x00c000c0);
            long result = Gdi.Rectangle(dc, 1, 1, 10, 10);
            Gdi.SetDCBrushColor(dc, 0x00303030);
            Gdi.SetDCPenColor(dc, 0x0000ff00);
            result = Mix(result, Gdi.Rectangle(dc, 6, 6, 15, 15));
            result = Mix(result, Gdi.PatBlt(dc, 0, 12, 4, 4, Patcopy));
            Gdi.SelectObject(dc, Gdi.GetStockObject(0));
            Gdi.SelectObject(dc, Gdi.GetStockObject(BlackPen));
            return Mix(Canvas.Close(), result);
        }

        // CreateBitmap with initial 32-bpp bits, blitted into the canvas.
        public static long InitialBits()
        {
            int* bits = stackalloc int[6 * 4];
            for (int i = 0; i < 24; i++) bits[i] = unchecked(i * 0x0a0b0c + (i << 24));
            IntPtr bitmap = Gdi.CreateBitmap(6, 4, 1, 32, bits);
            IntPtr source = Gdi.CreateCompatibleDC(IntPtr.Zero);
            IntPtr old = Gdi.SelectObject(source, bitmap);
            IntPtr dc = Canvas.Open(10, 8);
            long result = Gdi.BitBlt(dc, 2, 2, 6, 4, source, 0, 0, Srccopy);
            result = Mix(result, Gdi.GetPixel(source, 5, 3));
            Gdi.SelectObject(source, old);
            Gdi.DeleteObject(bitmap);
            Gdi.DeleteDC(source);
            return Mix(Canvas.Close(), result);
        }
    }
}
