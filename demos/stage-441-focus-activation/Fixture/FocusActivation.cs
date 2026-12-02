using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 441 (#329 lane C3, decision 0127): activation, keyboard focus and enabling, declared with the
// CsWin32 shapes WinForms uses (decision 0107 words). None of these entries has a dedicated compiler
// binding.
public static unsafe class FocusActivation
{
    public static int ActivationError() => Marshal.GetLastPInvokeError();
    public static void SetActivationError(int error) => Marshal.SetLastPInvokeError(error);
    public static int ReadWord(nint address) => *(int*)address;

    public static nint DefaultActivation(nint hwnd, uint message, nuint wParam, nint lParam) =>
        DefWindowProcW(new HWND(hwnd), message, new WPARAM(wParam), new LPARAM(lParam)).Value;

    public static nint Activate(nint hwnd) => SetActiveWindow(new HWND(hwnd)).Value;
    public static nint ActiveWindow() => GetActiveWindow().Value;
    public static nint Focus(nint hwnd) => SetFocus(new HWND(hwnd)).Value;
    public static nint FocusedWindow() => GetFocus().Value;
    public static nint Foreground() => GetForegroundWindow().Value;
    public static int BringToForeground(nint hwnd) => SetForegroundWindow(new HWND(hwnd)).Value;
    public static int Enable(nint hwnd, int enable) => EnableWindow(new HWND(hwnd), new BOOL(enable)).Value;
    public static int Enabled(nint hwnd) => IsWindowEnabled(new HWND(hwnd)).Value;
    public static int Close(nint hwnd) => DestroyWindow(new HWND(hwnd)).Value;

    // Removes one queued message of any window, as a pump's PeekMessage(PM_REMOVE) does, and keeps it.
    private static MSG retrieved;
    public static int RetrieveOne()
    {
        MSG message = default;
        int result = PeekMessageW(&message, default, 0, 0, 1).Value;
        retrieved = message;
        return result;
    }
    public static nint RetrievedWindow() => retrieved.hwnd.Value;
    public static uint RetrievedMessage() => retrieved.message;
    public static nuint RetrievedWParam() => retrieved.wParam;
    public static nint RetrievedLParam() => retrieved.lParam;
    public static nint DispatchRetrieved()
    {
        MSG message = retrieved;
        return DispatchMessageW(&message).Value;
    }

    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT DefWindowProcW(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern HWND SetActiveWindow(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND GetActiveWindow();
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern HWND SetFocus(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND GetFocus();
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND GetForegroundWindow();
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL SetForegroundWindow(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL EnableWindow(HWND hwnd, BOOL enable);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL IsWindowEnabled(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL DestroyWindow(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL PeekMessageW(MSG* message, HWND hwnd, uint minimum, uint maximum, uint flags);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT DispatchMessageW(MSG* message);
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
