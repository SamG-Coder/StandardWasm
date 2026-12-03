using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 494 (#329 lane C3): child windows of guest-registered classes, with WinForms' CsWin32 shapes.
// Every WinForms control, Panel and UserControl is a WS_CHILD window that CreateWindowExW creates
// with its parent and its control ID in hMenu. The system error is read directly, as Stage 190 does.
public static unsafe class ChildWindows
{
    public static int ChildError() => Marshal.GetLastSystemError();
    public static void SetChildError(int error) => Marshal.SetLastSystemError(error);

    public static int RegisterChildClass(nint definition) => RegisterClassW((void*)definition);
    public static nint CreateChild(int exStyle, nint className, int style, int x, int y, int width, int height,
        nint parent, nint menu, nint instance) =>
        CreateWindowExW((WINDOW_EX_STYLE)exStyle, new PCWSTR((char*)className), default, (WINDOW_STYLE)style, x, y, width, height,
            new HWND((void*)parent), new HMENU((void*)menu), new HINSTANCE(instance), null).Value;
    public static int DestroyChild(nint hwnd) => DestroyWindow(new HWND((void*)hwnd)).Value;
    public static nint RelatedChild(nint hwnd, uint command) => GetWindow(new HWND((void*)hwnd), command).Value;
    public static nint ParentOfChild(nint hwnd) => GetParent(new HWND((void*)hwnd)).Value;
    public static nint ChildLong(nint hwnd, int index) => GetWindowLongW(new HWND((void*)hwnd), index);
    public static int ChildVisible(nint hwnd) => IsWindowVisible(new HWND((void*)hwnd)).Value;
    public static int PlaceChild(nint hwnd, nint after, int x, int y, int width, int height, uint flags) =>
        SetWindowPos(new HWND((void*)hwnd), new HWND((void*)after), x, y, width, height, flags).Value;
    public static nint DefaultChild(nint hwnd, uint message, nuint wParam, nint lParam) =>
        DefWindowProcW(new HWND((void*)hwnd), message, new WPARAM(wParam), new LPARAM(lParam)).Value;

    // Rectangles: the last one read, word by word.
    private static RECT rectangle;
    public static int ReadWindowRect(nint hwnd)
    {
        RECT rect = default;
        int result = GetWindowRect(new HWND((void*)hwnd), &rect).Value;
        rectangle = rect;
        return result;
    }
    public static int ReadClientRect(nint hwnd)
    {
        RECT rect = default;
        int result = GetClientRect(new HWND((void*)hwnd), &rect).Value;
        rectangle = rect;
        return result;
    }
    public static int RectWord(int index) =>
        index == 0 ? rectangle.left : index == 1 ? rectangle.top : index == 2 ? rectangle.right : rectangle.bottom;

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
    private static extern BOOL IsWindowVisible(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL SetWindowPos(HWND hwnd, HWND after, int x, int y, int width, int height, uint flags);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL GetWindowRect(HWND hwnd, RECT* rect);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL GetClientRect(HWND hwnd, RECT* rect);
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

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        internal int left, top, right, bottom;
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
