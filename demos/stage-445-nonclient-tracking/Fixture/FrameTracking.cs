using System.Runtime.InteropServices;
using Windows.Win32.Foundation;

// Stage 445 (#329 lane C3): DefWindowProcW's answers to the messages of Windows' move/size loop and
// to the non-client clicks that start it, with the CsWin32 shapes WinForms uses. Each call passes a
// RECT or MINMAXINFO in a native frame and keeps what DefWindowProcW leaves there.
public static unsafe class FrameTracking
{
    private static readonly int[] slots = new int[10];

    public static int Slot(int index) => slots[index];

    public static nint DefaultTracking(nint hwnd, uint message, nuint wParam, nint lParam) =>
        DefWindowProcW(new HWND(hwnd), message, new WPARAM(wParam), new LPARAM(lParam)).Value;

    // WM_MOVING / WM_SIZING: a RECT the procedure may change.
    public static nint DefaultWithRect(nint hwnd, uint message, nuint wParam, int left, int top, int right, int bottom)
    {
        int* rect = stackalloc int[4];
        rect[0] = left; rect[1] = top; rect[2] = right; rect[3] = bottom;
        nint result = DefWindowProcW(new HWND(hwnd), message, new WPARAM(wParam), new LPARAM((nint)rect)).Value;
        for (int i = 0; i < 4; i++) slots[i] = rect[i];
        return result;
    }

    // WM_GETMINMAXINFO: ten words, each starting at seed + index.
    public static nint DefaultWithMinMax(nint hwnd, int seed)
    {
        int* info = stackalloc int[10];
        for (int i = 0; i < 10; i++) info[i] = seed + i;
        nint result = DefWindowProcW(new HWND(hwnd), 0x0024, new WPARAM(0), new LPARAM((nint)info)).Value;
        for (int i = 0; i < 10; i++) slots[i] = info[i];
        return result;
    }

    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT DefWindowProcW(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam);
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
}
