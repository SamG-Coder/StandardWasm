using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 443 (#329 lane C3, decision 0129): the non-client frame. Frame metrics, AdjustWindowRectEx
// and DefWindowProcW's non-client messages, declared with the CsWin32 shapes WinForms uses.
public static unsafe class WindowFrame
{
    private static RECT adjusted;

    public static int FrameError() => Marshal.GetLastPInvokeError();
    public static void SetFrameError(int error) => Marshal.SetLastPInvokeError(error);

    public static nint DefaultFrame(nint hwnd, uint message, nuint wParam, nint lParam) =>
        DefWindowProcW(new HWND(hwnd), message, new WPARAM(wParam), new LPARAM(lParam)).Value;

    public static int FrameMetric(int index) => GetSystemMetrics((SYSTEM_METRICS_INDEX)index);

    public static int Adjust(int left, int top, int right, int bottom, uint style, int menu, uint extendedStyle)
    {
        RECT rect = new RECT { left = left, top = top, right = right, bottom = bottom };
        int result = AdjustWindowRectEx(&rect, (WINDOW_STYLE)style, new BOOL(menu), (WINDOW_EX_STYLE)extendedStyle).Value;
        adjusted = rect;
        return result;
    }

    // DefWindowProc(WM_NCCALCSIZE, TRUE) with a proposed window rectangle; the client comes back in
    // the first rectangle, which Adjusted* then reads.
    public static nint CalculateClient(nint hwnd, int left, int top, int right, int bottom)
    {
        // NCCALCSIZE_PARAMS: three rectangles and a WINDOWPOS pointer, here to a zeroed WINDOWPOS.
        byte* block = stackalloc byte[3 * 16 + 4 + 28];
        for (int i = 0; i < 3 * 16 + 4 + 28; i++) block[i] = 0;
        RECT* parameters = (RECT*)block;
        parameters[0] = new RECT { left = left, top = top, right = right, bottom = bottom };
        parameters[1] = parameters[0];
        parameters[2] = parameters[0];
        *(nint*)(block + 48) = (nint)(block + 52);
        nint result = DefWindowProcW(new HWND(hwnd), 0x0083, new WPARAM(1), new LPARAM((nint)parameters)).Value;
        adjusted = parameters[0];
        return result;
    }

    public static int AdjustedLeft() => adjusted.left;
    public static int AdjustedTop() => adjusted.top;
    public static int AdjustedRight() => adjusted.right;
    public static int AdjustedBottom() => adjusted.bottom;

    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT DefWindowProcW(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern int GetSystemMetrics(SYSTEM_METRICS_INDEX index);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL AdjustWindowRectEx(RECT* rect, WINDOW_STYLE style, BOOL menu, WINDOW_EX_STYLE extendedStyle);
}

namespace Windows.Win32.Foundation
{
    internal readonly struct HWND
    {
        private readonly nint value;
        internal HWND(nint value) => this.value = value;
        internal nint Value => value;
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
        public static implicit operator nuint(WPARAM value) => value.value;
    }

    internal readonly struct LPARAM
    {
        private readonly nint value;
        internal LPARAM(nint value) => this.value = value;
        public static implicit operator nint(LPARAM value) => value.value;
    }

    internal readonly struct LRESULT
    {
        private readonly nint value;
        internal nint Value => value;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        internal int left, top, right, bottom;
    }
}

namespace Windows.Win32.UI.WindowsAndMessaging
{
    internal enum SYSTEM_METRICS_INDEX
    {
    }

    [System.Flags]
    internal enum WINDOW_STYLE : uint
    {
    }

    [System.Flags]
    internal enum WINDOW_EX_STYLE : uint
    {
    }
}
