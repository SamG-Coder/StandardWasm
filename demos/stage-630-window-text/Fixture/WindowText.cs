using System;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 630 (#329, decision 0209): GDI text drawn straight onto a shown window. A borderless popup is
// shown; each Draw paints a background on the window's client DC, either GDI's FillRect (alpha 0) or an
// opaque one copied from a DIB section (alpha 0xFF), then draws a string with ExtTextOutW in the given
// quality, colours, background mode and options. Capture reads the client area back through GetDC and
// BitBlt, alpha included, as runs for PixelCount/PixelAt.
public static unsafe class WindowText
{
    private static WNDPROC procedure;
    private static nint module, window;
    private static readonly int[] runs = new int[2 * 32768];
    private static int runCount;
    private static readonly string[] texts = { "", "Hello, World", "Te, world! (fiAVry)", "   ", "Typing 123" };
    private static readonly string[] faces = { "Segoe UI", "Microsoft Sans Serif", "Tahoma" };

    private static LRESULT Procedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        // The window paints nothing itself: WM_ERASEBKGND and WM_PAINT validate and leave the pixels.
        if (message == 0x0014) return new LRESULT(1);
        if (message == 0x000f) { ValidateRect(hwnd, null); return new LRESULT(0); }
        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    // Registers the class and creates a hidden popup of the given client size at (x, y).
    public static int Init(int x, int y, int width, int height)
    {
        procedure = Procedure;
        module = GetModuleHandleW(null);
        nint* type = stackalloc nint[10];
        for (int i = 0; i < 10; i++) type[i] = 0;
        fixed (char* name = "StandardWasmStage630")
        {
            type[1] = Marshal.GetFunctionPointerForDelegate(procedure);
            type[4] = module;
            type[9] = (nint)name;
            if (RegisterClassW((nint)type) == 0) return 0;
            window = CreateWindowExW(0, (nint)name, 0, 0x80000000, x, y, width, height, 0, 0, module, 0);
        }
        return window != 0 ? 1 : 0;
    }

    // ShowWindow(SW_SHOWNOACTIVATE), then the queue is pumped empty.
    public static int Show()
    {
        int result = ShowWindow(window, 4);
        int* message = stackalloc int[7];
        while (PeekMessageW(message, 0, 0, 0, 1) != 0) DispatchMessageW(message);
        return result;
    }

    // Paints the background over the client area: COLORREF background through FillRect, or with opaque
    // set, the same colour with alpha 0xFF from a DIB section. Then draws texts[text] at (x, y) in the face,
    // em height, weight and lfQuality, with the text colour, background mode (1 TRANSPARENT, 2 OPAQUE)
    // and background colour, through ExtTextOutW with options (ETO_OPAQUE 2, ETO_CLIPPED 4) and the
    // rectangle (left, top, right, bottom) when options use one.
    public static int Draw(int background, int opaque, int face, int height, int weight, int quality, int textColor,
        int mode, int bkColor, int options, int left, int top, int right, int bottom, int x, int y, int text)
    {
        HDC dc = GetDC(new HWND(window));
        RECT* client = stackalloc RECT[1];
        GetClientRect(new HWND(window), client);
        if (opaque == 0)
        {
            nint brush = CreateSolidBrush(background);
            FillRect(dc.Value, (nint)client, brush);
            DeleteObject(brush);
        }
        else
        {
            int width = client->right, rows = client->bottom;
            int* header = stackalloc int[10];
            for (int i = 0; i < 10; i++) header[i] = 0;
            header[0] = 40; header[1] = width; header[2] = -rows; header[3] = 1 | (32 << 16);
            void* bits;
            nint memory = CreateCompatibleDC(dc.Value);
            nint section = CreateDIBSection(memory, header, 0, &bits, 0, 0);
            nint previous = SelectObject(memory, section);
            // COLORREF 0x00BBGGRR as a DIB pixel 0xAARRGGBB.
            int pixel = unchecked((int)0xff000000) | ((background & 0xff) << 16) | (background & 0xff00) | ((background >> 16) & 0xff);
            for (int i = 0; i < width * rows; i++) ((int*)bits)[i] = pixel;
            BitBlt(dc.Value, 0, 0, width, rows, memory, 0, 0, 0x00cc0020);
            SelectObject(memory, previous);
            DeleteObject(section);
            DeleteDC(memory);
        }
        int* logfont = stackalloc int[23];
        for (int i = 0; i < 23; i++) logfont[i] = 0;
        logfont[0] = -height;
        logfont[4] = weight;
        ((byte*)logfont)[23] = 1;         // DEFAULT_CHARSET
        ((byte*)logfont)[26] = (byte)quality;
        char* name = (char*)(logfont + 7);
        string faceName = faces[face];
        for (int i = 0; i < faceName.Length; i++) name[i] = faceName[i];
        nint font = CreateFontIndirectW((nint)logfont);
        nint oldFont = SelectObject(dc.Value, font);
        SetTextColor(dc.Value, textColor);
        SetBkMode(dc.Value, mode);
        SetBkColor(dc.Value, bkColor);
        RECT* rect = stackalloc RECT[1];
        rect->left = left; rect->top = top; rect->right = right; rect->bottom = bottom;
        int result;
        fixed (char* chars = texts[text])
            result = ExtTextOutW(dc.Value, x, y, options, options != 0 ? (nint)rect : 0, chars, texts[text].Length, null);
        SelectObject(dc.Value, oldFont);
        DeleteObject(font);
        ReleaseDC(new HWND(window), dc);
        return result;
    }

    // The client pixels through GetDC and BitBlt into a 32-bpp bitmap. Returns their hash; the pixels
    // stay, as runs, for PixelCount/PixelAt.
    public static int Capture(int width, int height)
    {
        HDC source = GetDC(new HWND(window));
        nint dc = CreateCompatibleDC(0);
        nint bitmap = CreateBitmap(width, height, 1, 32, null);
        nint previous = SelectObject(dc, bitmap);
        int blit = BitBlt(dc, 0, 0, width, height, source.Value, 0, 0, 0x00cc0020);
        ReleaseDC(new HWND(window), source);
        SelectObject(dc, previous);
        int* header = stackalloc int[10];
        for (int i = 0; i < 10; i++) header[i] = 0;
        header[0] = 40; header[1] = width; header[2] = -height; header[3] = 1 | (32 << 16);
        int count = width * height;
        int* target = stackalloc int[count];
        GetDIBits(dc, bitmap, 0, height, target, header, 0);
        int hash = blit;
        runCount = 0;
        for (int i = 0; i < count; i++)
        {
            hash = hash * 31 + target[i];
            if (runCount > 0 && runs[2 * runCount - 2] == target[i]) runs[2 * runCount - 1]++;
            else if (runCount < runs.Length / 2)
            {
                runs[2 * runCount] = target[i];
                runs[2 * runCount + 1] = 1;
                runCount++;
            }
        }
        DeleteObject(bitmap);
        DeleteDC(dc);
        return hash;
    }

    public static int Destroy() => DestroyWindow(new HWND(window)).Value;
    public static int PixelCount() => 2 * runCount;
    public static int PixelAt(int index) => runs[index];
    // The shared control-stage runner (Stage 497) reads these.
    public static int LogCount() => 0;
    public static int LogField(int index, int field) => 0;
    public static int ClearLog() => 0;
    public static int InitStep() => 0;

    [DllImport("KERNEL32.dll", ExactSpelling = true)] private static extern nint GetModuleHandleW(char* name);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern ushort RegisterClassW(nint definition);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern nint CreateWindowExW(int extended, nint kind, nint name, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint module, nint value);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern LRESULT DefWindowProcW(HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)] private static extern BOOL DestroyWindow(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL ValidateRect(HWND hwnd, RECT* rect);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL GetClientRect(HWND hwnd, RECT* rect);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern HDC GetDC(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern int ReleaseDC(HWND hwnd, HDC dc);
    [DllImport("user32")] private static extern int ShowWindow(nint hwnd, int command);
    [DllImport("user32")] private static extern int PeekMessageW(int* message, nint hwnd, int first, int last, int remove);
    [DllImport("user32")] private static extern nint DispatchMessageW(int* message);
    [DllImport("user32")] private static extern int FillRect(nint dc, nint rect, nint brush);
    [DllImport("gdi32")] private static extern nint CreateFontIndirectW(nint logfont);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateBitmap(int width, int height, int planes, int bits, void* data);
    [DllImport("gdi32")] private static extern nint CreateDIBSection(nint dc, int* info, int usage, void** bits, nint section, int offset);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint value);
    [DllImport("gdi32")] private static extern nint CreateSolidBrush(int color);
    [DllImport("gdi32")] private static extern int DeleteObject(nint value);
    [DllImport("gdi32")] private static extern int DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern int SetTextColor(nint dc, int color);
    [DllImport("gdi32")] private static extern int SetBkColor(nint dc, int color);
    [DllImport("gdi32")] private static extern int SetBkMode(nint dc, int mode);
    [DllImport("gdi32")] private static extern int ExtTextOutW(nint dc, int x, int y, int options, nint rect, char* text, int count, int* dx);
    [DllImport("gdi32")] private static extern int BitBlt(nint dc, int x, int y, int width, int height, nint source, int sx, int sy, int rop);
    [DllImport("gdi32")] private static extern int GetDIBits(nint dc, nint bitmap, int start, int lines, int* bits, int* info, int usage);
}

namespace Windows.Win32.Foundation
{
    internal readonly unsafe struct HWND
    {
        private readonly void* value;
        internal HWND(nint value) => this.value = (void*)value;
        internal nint Value => (nint)value;
    }

    internal readonly struct BOOL
    {
        private readonly int value;
        internal BOOL(int value) => this.value = value;
        internal int Value => value;
    }

    internal readonly struct WPARAM
    {
        private readonly nuint value;
        internal WPARAM(nuint value) => this.value = value;
        internal nuint Value => value;
    }

    internal readonly struct LPARAM
    {
        private readonly nint value;
        internal LPARAM(nint value) => this.value = value;
        internal nint Value => value;
    }

    internal readonly struct LRESULT
    {
        private readonly nint value;
        internal LRESULT(nint value) => this.value = value;
        internal nint Value => value;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        internal int left, top, right, bottom;
    }
}

namespace Windows.Win32.Graphics.Gdi
{
    internal readonly struct HDC
    {
        private readonly nint value;
        internal nint Value => value;
    }
}

namespace Windows.Win32.UI.WindowsAndMessaging
{
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate Windows.Win32.Foundation.LRESULT WNDPROC(Windows.Win32.Foundation.HWND hWnd, uint msg,
        Windows.Win32.Foundation.WPARAM wParam, Windows.Win32.Foundation.LPARAM lParam);
}
