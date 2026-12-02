using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 371 (#329 lane C): window geometry and destruction with the CsWin32 shapes WinForms uses.
// SetWindowPos takes its flags as an enum and HWND_* insertion handles by value (decision 0107).
public static unsafe class WindowGeometry
{
    private static RECT last;

    public static int Left() => last.left;
    public static int Top() => last.top;
    public static int Right() => last.right;
    public static int Bottom() => last.bottom;
    public static int ReadInt(nint address) => *(int*)address;
    public static int SavedError() => Marshal.GetLastPInvokeError();
    public static void SetSavedError(int error) => Marshal.SetLastPInvokeError(error);

    public static int WindowRect(nint hwnd)
    {
        RECT rect = default;
        int result = GetWindowRect(new HWND(hwnd), &rect).Value;
        last = rect;
        return result;
    }

    public static int ClientRect(nint hwnd)
    {
        RECT rect = default;
        int result = GetClientRect(new HWND(hwnd), &rect).Value;
        last = rect;
        return result;
    }

    public static int SetPosition(nint hwnd, nint after, int x, int y, int width, int height, uint flags) =>
        SetWindowPos(new HWND(hwnd), new HWND(after), x, y, width, height, (SET_WINDOW_POS_FLAGS)flags).Value;
    public static int Move(nint hwnd, int x, int y, int width, int height, int repaint) =>
        MoveWindow(new HWND(hwnd), x, y, width, height, new BOOL(repaint)).Value;
    public static int Destroy(nint hwnd) => DestroyWindow(new HWND(hwnd)).Value;
    public static nint Parent(nint hwnd) => GetParent(new HWND(hwnd)).Value;
    public static nint DefaultProcedure(nint hwnd, uint message, nuint wParam, nint lParam) =>
        DefWindowProcW(new HWND(hwnd), message, new WPARAM(wParam), new LPARAM(lParam)).Value;

    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL GetWindowRect(HWND hwnd, RECT* rect);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL GetClientRect(HWND hwnd, RECT* rect);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL SetWindowPos(HWND hwnd, HWND after, int x, int y, int width, int height, SET_WINDOW_POS_FLAGS flags);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL MoveWindow(HWND hwnd, int x, int y, int width, int height, BOOL repaint);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL DestroyWindow(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern HWND GetParent(HWND hwnd);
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
    }

    internal readonly struct LPARAM
    {
        private readonly nint value;
        internal LPARAM(nint value) => this.value = value;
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
    [System.Flags]
    internal enum SET_WINDOW_POS_FLAGS : uint
    {
    }
}
