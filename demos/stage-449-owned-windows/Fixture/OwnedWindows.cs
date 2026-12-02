using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 449 (#329 lane C3): owned windows, with WinForms' CsWin32 shapes. WinForms owns its dialogs,
// tooltips and owned forms: CreateWindowExW with a non-child parent, and Form.Owner, which sets
// GWLP_HWNDPARENT. The system error is read directly, as Stage 190 reads it.
public static unsafe class OwnedWindows
{
    public static int OwnedError() => Marshal.GetLastSystemError();
    public static void SetOwnedError(int error) => Marshal.SetLastSystemError(error);

    public static int RegisterOwnedClass(nint definition) => RegisterClassW((void*)definition);
    public static nint CreateOwned(int exStyle, nint className, int style, int x, int y, int width, int height, nint parent, nint instance) =>
        CreateWindowExW((WINDOW_EX_STYLE)exStyle, new PCWSTR((char*)className), default, (WINDOW_STYLE)style, x, y, width, height,
            new HWND((void*)parent), default, new HINSTANCE(instance), null).Value;
    public static int DestroyOwned(nint hwnd) => DestroyWindow(new HWND((void*)hwnd)).Value;
    public static nint RelatedOwned(nint hwnd, uint command) => GetWindow(new HWND((void*)hwnd), command).Value;
    public static nint ParentOf(nint hwnd) => GetParent(new HWND((void*)hwnd)).Value;
    public static nint OwnerLong(nint hwnd, int index) => GetWindowLongW(new HWND((void*)hwnd), index);
    public static nint SetOwnerLong(nint hwnd, int index, nint value) => SetWindowLongW(new HWND((void*)hwnd), index, value);
    public static nint ActivateOwned(nint hwnd) => SetActiveWindow(new HWND((void*)hwnd)).Value;
    public static int EnableOwned(nint hwnd, int enable) => EnableWindow(new HWND((void*)hwnd), new BOOL(enable)).Value;
    public static nint DefaultOwned(nint hwnd, uint message, nuint wParam, nint lParam) =>
        DefWindowProcW(new HWND((void*)hwnd), message, new WPARAM(wParam), new LPARAM(lParam)).Value;

    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern ushort RegisterClassW(void* definition);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND CreateWindowExW(WINDOW_EX_STYLE exStyle, PCWSTR className, PCWSTR caption,
        WINDOW_STYLE style, int x, int y, int width, int height, HWND parent, HMENU menu, HINSTANCE instance, void* data);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL DestroyWindow(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND GetWindow(HWND hwnd, uint command);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND GetParent(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern nint GetWindowLongW(HWND window, int index);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern nint SetWindowLongW(HWND window, int index, nint value);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND SetActiveWindow(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL EnableWindow(HWND hwnd, BOOL enable);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT DefWindowProcW(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam);
}

namespace Windows.Win32.Foundation
{
    internal readonly struct HINSTANCE
    {
        internal readonly nint Value;
        internal HINSTANCE(nint value) => Value = value;
    }

    internal readonly unsafe struct PCWSTR
    {
        internal readonly char* Value;
        internal PCWSTR(char* value) => Value = value;
    }

    internal readonly unsafe struct HWND
    {
        private readonly void* pointer;
        internal HWND(void* value) => pointer = value;
        internal nint Value => (nint)pointer;
    }

    internal readonly struct BOOL
    {
        internal readonly int Value;
        internal BOOL(int value) => Value = value;
    }

    internal readonly struct WPARAM
    {
        internal readonly nuint Value;
        internal WPARAM(nuint value) => Value = value;
    }

    internal readonly struct LPARAM
    {
        internal readonly nint Value;
        internal LPARAM(nint value) => Value = value;
    }

    internal readonly struct LRESULT
    {
        internal readonly nint Value;
        internal LRESULT(nint value) => Value = value;
    }
}

namespace Windows.Win32.UI.WindowsAndMessaging
{
    internal enum WINDOW_EX_STYLE : uint { None }
    internal enum WINDOW_STYLE : uint { Overlapped }

    internal readonly unsafe struct HMENU
    {
        internal readonly void* Value;
        internal HMENU(void* value) => Value = value;
    }
}
