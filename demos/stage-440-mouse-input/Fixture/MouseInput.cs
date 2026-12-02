using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 440 (#329 lane C3, decision 0126): mouse capture, mouse tracking, cursors and coordinate
// translation, declared with the CsWin32 shapes WinForms uses (decision 0107 words; POINT and
// TRACKMOUSEEVENT by pointer). None of these entries has a dedicated compiler binding.
public static unsafe class MouseInput
{
    private static POINT point;
    private static TRACKMOUSEEVENT tracked;

    public static int PointX() => point.x;
    public static int PointY() => point.y;
    public static int MouseError() => Marshal.GetLastPInvokeError();
    public static void SetMouseError(int error) => Marshal.SetLastPInvokeError(error);

    public static nint DefaultProcedure(nint hwnd, uint message, nuint wParam, nint lParam) =>
        DefWindowProcW(new HWND(hwnd), message, new WPARAM(wParam), new LPARAM(lParam)).Value;

    public static nint Capture(nint hwnd) => SetCapture(new HWND(hwnd)).Value;
    public static nint Captured() => GetCapture().Value;
    public static int Release() => ReleaseCapture().Value;

    public static int ToScreen(nint hwnd, int x, int y)
    {
        POINT local = new POINT { x = x, y = y };
        int result = ClientToScreen(new HWND(hwnd), &local).Value;
        point = local;
        return result;
    }

    public static int ToClient(nint hwnd, int x, int y)
    {
        POINT local = new POINT { x = x, y = y };
        int result = ScreenToClient(new HWND(hwnd), &local).Value;
        point = local;
        return result;
    }

    // One point through MapWindowPoints. The result packs the horizontal offset in the low word and
    // the vertical offset in the high word.
    public static int MapPoint(nint from, nint to, int x, int y)
    {
        POINT local = new POINT { x = x, y = y };
        int result = MapWindowPoints(new HWND(from), new HWND(to), &local, 1);
        point = local;
        return result;
    }

    public static int CursorPosition()
    {
        POINT local = default;
        int result = GetCursorPos(&local).Value;
        point = local;
        return result;
    }

    public static uint MessagePosition() => GetMessagePos();

    public static int Track(uint size, uint flags, nint hwnd, uint hoverTime)
    {
        TRACKMOUSEEVENT request = new TRACKMOUSEEVENT { cbSize = size, dwFlags = (TRACKMOUSEEVENT_FLAGS)flags,
            hwndTrack = new HWND(hwnd), dwHoverTime = hoverTime };
        int result = TrackMouseEvent(&request).Value;
        tracked = request;
        return result;
    }

    public static uint TrackedSize() => tracked.cbSize;
    public static uint TrackedFlags() => (uint)tracked.dwFlags;
    public static nint TrackedWindow() => tracked.hwndTrack.Value;
    public static uint TrackedHover() => tracked.dwHoverTime;

    // LoadCursor(NULL, IDC_*): the system cursor ID crosses as a PCWSTR holding the resource ordinal.
    public static nint SystemCursor(int id) => LoadCursor(default, new PCWSTR((char*)id)).Value;
    public static nint ChangeCursor(nint cursor) => SetCursor(new HCURSOR(cursor)).Value;
    public static nint CurrentCursor() => GetCursor().Value;

    public static int Metric(int index) => GetSystemMetrics((SYSTEM_METRICS_INDEX)index);
    public static uint DoubleClickTime() => GetDoubleClickTime();

    // A SystemParametersInfo query that returns one UINT, or -1 when the call fails.
    public static int MouseParameter(uint action)
    {
        uint value = 0x5a5a5a5a;
        return SystemParametersInfoW((SYSTEM_PARAMETERS_INFO_ACTION)action, 0, &value, 0).Value == 0 ? -1 : (int)value;
    }

    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT DefWindowProcW(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern HWND SetCapture(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND GetCapture();
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL ReleaseCapture();
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL ClientToScreen(HWND hwnd, POINT* point);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL ScreenToClient(HWND hwnd, POINT* point);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int MapWindowPoints(HWND from, HWND to, POINT* points, uint count);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL GetCursorPos(POINT* point);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern uint GetMessagePos();
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL TrackMouseEvent(TRACKMOUSEEVENT* request);
    [DllImport("USER32.dll", ExactSpelling = true, EntryPoint = "LoadCursorW", SetLastError = true)]
    private static extern HCURSOR LoadCursor(HINSTANCE instance, PCWSTR name);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern HCURSOR SetCursor(HCURSOR cursor);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HCURSOR GetCursor();
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern int GetSystemMetrics(SYSTEM_METRICS_INDEX index);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern uint GetDoubleClickTime();
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL SystemParametersInfoW(SYSTEM_PARAMETERS_INFO_ACTION action, uint parameter, void* value,
        SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS update);
}

namespace Windows.Win32.Foundation
{
    internal readonly struct HINSTANCE
    {
        private readonly nint value;
    }

    internal readonly unsafe struct PCWSTR
    {
        private readonly char* value;
        internal PCWSTR(char* value) => this.value = value;
    }
}

namespace Windows.Win32.UI.WindowsAndMessaging
{
    internal readonly struct HCURSOR
    {
        private readonly nint value;
        internal HCURSOR(nint value) => this.value = value;
        internal nint Value => value;
    }

    internal enum SYSTEM_METRICS_INDEX
    {
    }

    internal enum SYSTEM_PARAMETERS_INFO_ACTION : uint
    {
    }

    [System.Flags]
    internal enum SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS : uint
    {
    }
}

namespace Windows.Win32.UI.Input.KeyboardAndMouse
{
    [System.Flags]
    internal enum TRACKMOUSEEVENT_FLAGS : uint
    {
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct TRACKMOUSEEVENT
    {
        internal uint cbSize;
        internal TRACKMOUSEEVENT_FLAGS dwFlags;
        internal HWND hwndTrack;
        internal uint dwHoverTime;
    }
}
