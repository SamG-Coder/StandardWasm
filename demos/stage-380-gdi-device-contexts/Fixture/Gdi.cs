using System;
using System.Runtime.InteropServices;

namespace GdiFixture
{
    // Win32 structures with the x86 layouts gdi32 and user32 read and write. Character fields
    // are declared as ushort: the P/Invoke lowering admits no char* yet (decision 0083), and
    // UTF-16 code units are what the native side sees in either case.
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct Size { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapInfoHeader
    {
        public int Size, Width, Height;
        public ushort Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapObject
    {
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, BitsPixel;
        public int Bits;
    }

    [StructLayout(LayoutKind.Sequential)] public struct LogPen { public int Style, Width, WidthY, Color; }
    [StructLayout(LayoutKind.Sequential)] public struct LogBrush { public int Style, Color, Hatch; }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct LogFont
    {
        public int Height, Width, Escapement, Orientation, Weight;
        public byte Italic, Underline, StrikeOut, CharSet, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
        public fixed ushort FaceName[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TextMetric
    {
        public int Height, Ascent, Descent, InternalLeading, ExternalLeading, AveCharWidth, MaxCharWidth, Weight, Overhang,
            DigitizedAspectX, DigitizedAspectY;
        public ushort FirstChar, LastChar, DefaultChar, BreakChar;
        public byte Italic, Underlined, StruckOut, PitchAndFamily, CharSet;
    }

    public static unsafe class Faces
    {
        // LOGFONTW.lfFaceName starts at byte 28. Writing through a pointer keeps the kernels to
        // the pointer forms the P/Invoke lowering admits.
        public static void Write(LogFont* font, string face)
        {
            ushort* name = (ushort*)((byte*)font + 28);
            for (int i = 0; i < face.Length; i++) name[i] = face[i];
        }

        public static ushort Read(LogFont* font, int index) => ((ushort*)((byte*)font + 28))[index];
    }

    public static unsafe class Gdi
    {
        [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] public static extern int DeleteDC(IntPtr dc);
        [DllImport("gdi32")] public static extern int SaveDC(IntPtr dc);
        [DllImport("gdi32")] public static extern int RestoreDC(IntPtr dc, int level);
        [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
        [DllImport("gdi32")] public static extern IntPtr GetCurrentObject(IntPtr dc, int type);
        [DllImport("gdi32")] public static extern int GetObjectType(IntPtr value);
        [DllImport("gdi32")] public static extern int DeleteObject(IntPtr value);
        [DllImport("gdi32")] public static extern IntPtr GetStockObject(int index);
        [DllImport("gdi32", EntryPoint = "GetObjectW")] public static extern int GetObject(IntPtr value, int size, void* buffer);
        [DllImport("gdi32")] public static extern IntPtr CreatePen(int style, int width, int color);
        [DllImport("gdi32")] public static extern IntPtr CreatePenIndirect(LogPen* pen);
        [DllImport("gdi32")] public static extern IntPtr CreateSolidBrush(int color);
        [DllImport("gdi32")] public static extern IntPtr CreateBrushIndirect(LogBrush* brush);
        [DllImport("gdi32")] public static extern IntPtr CreateBitmap(int width, int height, int planes, int bitCount, void* bits);
        [DllImport("gdi32")] public static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
        [DllImport("gdi32")] public static extern int GetDIBits(IntPtr dc, IntPtr bitmap, int start, int lines, void* bits, BitmapInfoHeader* info, int usage);
        [DllImport("gdi32")] public static extern int SetDCBrushColor(IntPtr dc, int color);
        [DllImport("gdi32")] public static extern int SetDCPenColor(IntPtr dc, int color);
        [DllImport("gdi32")] public static extern int GetDCBrushColor(IntPtr dc);
        [DllImport("gdi32")] public static extern int GetDCPenColor(IntPtr dc);
        [DllImport("gdi32")] public static extern int GetDeviceCaps(IntPtr dc, int index);

        [DllImport("gdi32")] public static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32")] public static extern IntPtr CreateRectRgnIndirect(Rect* rect);
        [DllImport("gdi32")] public static extern int SetRectRgn(IntPtr region, int left, int top, int right, int bottom);
        [DllImport("gdi32")] public static extern int CombineRgn(IntPtr destination, IntPtr first, IntPtr second, int mode);
        [DllImport("gdi32")] public static extern int OffsetRgn(IntPtr region, int x, int y);
        [DllImport("gdi32")] public static extern int GetRgnBox(IntPtr region, Rect* box);
        [DllImport("gdi32")] public static extern int PtInRegion(IntPtr region, int x, int y);
        [DllImport("gdi32")] public static extern int RectInRegion(IntPtr region, Rect* rect);
        [DllImport("gdi32")] public static extern int EqualRgn(IntPtr first, IntPtr second);
        [DllImport("gdi32")] public static extern int SelectClipRgn(IntPtr dc, IntPtr region);
        [DllImport("gdi32")] public static extern int ExtSelectClipRgn(IntPtr dc, IntPtr region, int mode);
        [DllImport("gdi32")] public static extern int GetClipBox(IntPtr dc, Rect* box);
        [DllImport("gdi32")] public static extern int GetClipRgn(IntPtr dc, IntPtr region);
        [DllImport("gdi32")] public static extern int IntersectClipRect(IntPtr dc, int left, int top, int right, int bottom);
        [DllImport("gdi32")] public static extern int ExcludeClipRect(IntPtr dc, int left, int top, int right, int bottom);
        [DllImport("gdi32")] public static extern int OffsetClipRgn(IntPtr dc, int x, int y);
        [DllImport("gdi32")] public static extern int PtVisible(IntPtr dc, int x, int y);

        [DllImport("gdi32")] public static extern int SetViewportOrgEx(IntPtr dc, int x, int y, Point* previous);
        [DllImport("gdi32")] public static extern int GetViewportOrgEx(IntPtr dc, Point* origin);
        [DllImport("gdi32")] public static extern int OffsetViewportOrgEx(IntPtr dc, int x, int y, Point* previous);
        [DllImport("gdi32")] public static extern int SetWindowOrgEx(IntPtr dc, int x, int y, Point* previous);
        [DllImport("gdi32")] public static extern int GetWindowOrgEx(IntPtr dc, Point* origin);
        [DllImport("gdi32")] public static extern int OffsetWindowOrgEx(IntPtr dc, int x, int y, Point* previous);
        [DllImport("gdi32")] public static extern int SetMapMode(IntPtr dc, int mode);
        [DllImport("gdi32")] public static extern int GetMapMode(IntPtr dc);
        [DllImport("gdi32")] public static extern int SetGraphicsMode(IntPtr dc, int mode);
        [DllImport("gdi32")] public static extern int GetGraphicsMode(IntPtr dc);
        [DllImport("gdi32")] public static extern int SetBrushOrgEx(IntPtr dc, int x, int y, Point* previous);
        [DllImport("gdi32")] public static extern int GetBrushOrgEx(IntPtr dc, Point* origin);
        [DllImport("gdi32")] public static extern int MoveToEx(IntPtr dc, int x, int y, Point* previous);
        [DllImport("gdi32")] public static extern int GetCurrentPositionEx(IntPtr dc, Point* position);

        [DllImport("gdi32")] public static extern int LineTo(IntPtr dc, int x, int y);
        [DllImport("gdi32")] public static extern int Polyline(IntPtr dc, Point* points, int count);
        [DllImport("gdi32")] public static extern int Rectangle(IntPtr dc, int left, int top, int right, int bottom);
        [DllImport("gdi32")] public static extern int PatBlt(IntPtr dc, int x, int y, int width, int height, int rop);
        [DllImport("gdi32")] public static extern int BitBlt(IntPtr dc, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, int rop);
        [DllImport("gdi32")] public static extern int StretchBlt(IntPtr dc, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, int rop);
        [DllImport("gdi32")] public static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32")] public static extern int GetStretchBltMode(IntPtr dc);
        [DllImport("gdi32")] public static extern int GetPixel(IntPtr dc, int x, int y);
        [DllImport("gdi32")] public static extern int SetPixel(IntPtr dc, int x, int y, int color);
        [DllImport("gdi32")] public static extern int SetROP2(IntPtr dc, int mode);
        [DllImport("gdi32")] public static extern int GetROP2(IntPtr dc);

        [DllImport("gdi32")] public static extern int SetTextColor(IntPtr dc, int color);
        [DllImport("gdi32")] public static extern int GetTextColor(IntPtr dc);
        [DllImport("gdi32")] public static extern int SetBkColor(IntPtr dc, int color);
        [DllImport("gdi32")] public static extern int GetBkColor(IntPtr dc);
        [DllImport("gdi32")] public static extern int SetBkMode(IntPtr dc, int mode);
        [DllImport("gdi32")] public static extern int GetBkMode(IntPtr dc);
        [DllImport("gdi32")] public static extern int SetTextAlign(IntPtr dc, int align);
        [DllImport("gdi32")] public static extern int GetTextAlign(IntPtr dc);
        [DllImport("gdi32")] public static extern IntPtr CreateFontIndirectW(LogFont* font);
        [DllImport("gdi32")] public static extern int GetTextMetricsW(IntPtr dc, TextMetric* metric);
        [DllImport("gdi32")] public static extern int GetTextExtentPoint32W(IntPtr dc, ushort* text, int count, Size* size);
        [DllImport("gdi32")] public static extern int GetTextFaceW(IntPtr dc, int count, ushort* face);

        [DllImport("user32")] public static extern int FillRect(IntPtr dc, Rect* rect, IntPtr brush);
        [DllImport("user32")] public static extern int FrameRect(IntPtr dc, Rect* rect, IntPtr brush);
        [DllImport("user32")] public static extern int GetSysColor(int index);
        [DllImport("user32")] public static extern IntPtr GetSysColorBrush(int index);

        // Not implemented by the browser host in this milestone: a located diagnostic names it.
        [DllImport("gdi32")] public static extern int Ellipse(IntPtr dc, int left, int top, int right, int bottom);
    }

    // A 32-bpp drawing target: a memory DC with a CreateBitmap bitmap selected, as WinForms'
    // buffered graphics creates one, read back with GetDIBits. Static state instead of out
    // parameters keeps the kernels free of managed byrefs.
    public static unsafe class Canvas
    {
        public static IntPtr Dc, Bitmap, Previous;
        public static int Width, Height;
        // The last pixels read, kept for the oracle's evidence images.
        public static int[] Captured;

        public static IntPtr Open(int width, int height)
        {
            Width = width;
            Height = height;
            Dc = Gdi.CreateCompatibleDC(IntPtr.Zero);
            Bitmap = Gdi.CreateBitmap(width, height, 1, 32, null);
            Previous = Gdi.SelectObject(Dc, Bitmap);
            return Dc;
        }

        // Deselects and frees the target, then returns an FNV-1a hash of its top-down 32-bpp
        // pixels, so every byte, including the high one, is compared.
        public static long Close()
        {
            Gdi.SelectObject(Dc, Previous);
            int count = Width * Height;
            int* pixels = stackalloc int[count];
            // An initializer, not field stores: the compiler lowers stores into an address-taken
            // struct local only through a whole-value initialization (decision 0083).
            BitmapInfoHeader info = new BitmapInfoHeader { Size = 40, Width = Width, Height = -Height, Planes = 1, BitCount = 32 };
            int lines = Gdi.GetDIBits(Dc, Bitmap, 0, Height, pixels, &info, 0);
            Gdi.DeleteObject(Bitmap);
            Gdi.DeleteDC(Dc);
            Captured = new int[count];
            long hash = unchecked((long)0xcbf29ce484222325);
            for (int i = 0; i < count; i++)
            {
                Captured[i] = pixels[i];
                hash = unchecked((hash ^ (uint)pixels[i]) * 0x100000001b3);
            }
            return lines == Height ? hash : -lines - 1;
        }
    }
}
