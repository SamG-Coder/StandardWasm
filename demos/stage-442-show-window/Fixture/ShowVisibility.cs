using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 442 (#329 lane C3, decision 0132): ShowWindow, visibility and SetWindowPos show/hide,
// declared with the CsWin32 shapes WinForms uses (decision 0107 words).
public static unsafe class ShowVisibility
{
    public static int ShowError() => Marshal.GetLastPInvokeError();
    public static void SetShowError(int error) => Marshal.SetLastPInvokeError(error);
    public static int ReadShowWord(nint address) => *(int*)address;

    public static nint DefaultShow(nint hwnd, uint message, nuint wParam, nint lParam) =>
        DefWindowProcW(new HWND(hwnd), message, new WPARAM(wParam), new LPARAM(lParam)).Value;

    public static int Show(nint hwnd, int command) => ShowWindow(new HWND(hwnd), (SHOW_WINDOW_CMD)command).Value;
    public static int Visible(nint hwnd) => IsWindowVisible(new HWND(hwnd)).Value;
    public static int Minimized(nint hwnd) => IsIconic(new HWND(hwnd)).Value;
    public static int Maximized(nint hwnd) => IsZoomed(new HWND(hwnd)).Value;
    public static nint Active() => GetActiveWindow().Value;
    public static nint Activate(nint hwnd) => SetActiveWindow(new HWND(hwnd)).Value;
    public static int Place(nint hwnd, nint after, int x, int y, int width, int height, uint flags) =>
        SetWindowPos(new HWND(hwnd), new HWND(after), x, y, width, height, (SET_WINDOW_POS_FLAGS)flags).Value;

    // Removes one queued message, as a pump's PeekMessage(PM_REMOVE) does, and keeps it.
    private static MSG taken;
    public static int TakeOne()
    {
        MSG message = default;
        int result = PeekMessageW(&message, default, 0, 0, 1).Value;
        taken = message;
        return result;
    }
    public static nint TakenWindow() => taken.hwnd.Value;
    public static uint TakenMessage() => taken.message;
    public static nuint TakenWParam() => taken.wParam;
    public static nint TakenLParam() => taken.lParam;

    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT DefWindowProcW(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL ShowWindow(HWND hwnd, SHOW_WINDOW_CMD command);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL IsWindowVisible(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL IsIconic(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL IsZoomed(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND GetActiveWindow();
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND SetActiveWindow(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL SetWindowPos(HWND hwnd, HWND after, int x, int y, int width, int height, SET_WINDOW_POS_FLAGS flags);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL PeekMessageW(MSG* message, HWND hwnd, uint minimum, uint maximum, uint flags);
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

namespace Windows.Win32.UI.WindowsAndMessaging
{
    internal enum SHOW_WINDOW_CMD
    {
    }

    [System.Flags]
    internal enum SET_WINDOW_POS_FLAGS : uint
    {
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MSG
    {
        internal HWND hwnd;
        internal uint message;
        internal WPARAM wParam;
        internal LPARAM lParam;
        internal uint time;
        internal int x, y;
    }
}
