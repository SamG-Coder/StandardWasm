using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

// Stage 420 (#329 lane C, decision 0116 handoff): window device contexts are lane D's GDI DCs.
// GetDC, ReleaseDC, BeginPaint and EndPaint come from USER32; GetClipBox, FillRect and GetPixel
// run on the returned DC. The values a test reads are kept in statics.
public static unsafe class DeviceContextGuest
{
    // Scalars, not struct copies: copying a struct with a nested struct into a static field
    // currently loses the nested fields (#356).
    private static int boxLeft, boxTop, boxRight, boxBottom, paintErase, paintLeft, paintTop, paintRight, paintBottom;

    public static int BoxLeft() => boxLeft;
    public static int BoxTop() => boxTop;
    public static int BoxRight() => boxRight;
    public static int BoxBottom() => boxBottom;
    public static int PaintErase() => paintErase;
    public static int PaintLeft() => paintLeft;
    public static int PaintTop() => paintTop;
    public static int PaintRight() => paintRight;
    public static int PaintBottom() => paintBottom;

    private static void KeepBox(RECT* rect)
    {
        boxLeft = rect->left; boxTop = rect->top; boxRight = rect->right; boxBottom = rect->bottom;
    }

    public static int InvalidateArea(nint hwnd, int left, int top, int right, int bottom, int erase)
    {
        RECT rect = new RECT { left = left, top = top, right = right, bottom = bottom };
        return InvalidateRect(new HWND(hwnd), &rect, new BOOL(erase)).Value;
    }

    public static nint Get(nint hwnd) => GetDC(new HWND(hwnd)).Value;
    public static int Release(nint hwnd, nint hdc) => ReleaseDC(new HWND(hwnd), *(HDC*)&hdc);

    public static int ClipBox(nint hdc)
    {
        RECT rect = default;
        int kind = GetClipBox(*(HDC*)&hdc, &rect);
        KeepBox(&rect);
        return kind;
    }

    // BeginPaint, then the clip box, a fill of the whole update area and a pixel read inside it,
    // then EndPaint. Returns the HDC; the other values are in the statics.
    public static nint PaintPass(nint hwnd, int x, int y, int brush)
    {
        PAINTSTRUCT ps = default;
        HDC hdc = BeginPaint(new HWND(hwnd), &ps);
        BOOL erase = ps.fErase; // a call on the field's address is #271
        paintErase = erase.Value;
        paintLeft = ps.rcPaint.left; paintTop = ps.rcPaint.top; paintRight = ps.rcPaint.right; paintBottom = ps.rcPaint.bottom;
        RECT rect = default;
        GetClipBox(hdc, &rect);
        KeepBox(&rect);
        RECT whole = new RECT { left = -1000, top = -1000, right = 1000, bottom = 1000 };
        fillResult = FillRect(hdc, &whole, (nint)brush);
        pixel = GetPixel(hdc, x, y);
        EndPaint(new HWND(hwnd), &ps);
        return hdc.Value;
    }

    private static int fillResult;
    private static uint pixel;
    public static int FillResult() => fillResult;
    public static uint Pixel() => pixel;

    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL InvalidateRect(HWND hwnd, RECT* rect, BOOL erase);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HDC GetDC(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern int ReleaseDC(HWND hwnd, HDC hdc);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HDC BeginPaint(HWND hwnd, PAINTSTRUCT* paint);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL EndPaint(HWND hwnd, PAINTSTRUCT* paint);
    [DllImport("GDI32.dll", ExactSpelling = true)]
    private static extern int GetClipBox(HDC hdc, RECT* rect);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern int FillRect(HDC hdc, RECT* rect, nint brush);
    [DllImport("GDI32.dll", ExactSpelling = true)]
    private static extern uint GetPixel(HDC hdc, int x, int y);
}
