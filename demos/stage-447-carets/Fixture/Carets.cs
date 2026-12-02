using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

// Stage 447 (#329 lane C3): the caret entries, with WinForms' CsWin32 shapes. TextBoxBase and the
// controls that draw their own text call ShowCaret and HideCaret; an edit control creates, moves
// and destroys its caret as it gains and loses focus. The Stage 340 paint guest (linked) supplies
// HWND, BOOL and BeginPaint/EndPaint, which hide and show the caret.
public static unsafe class Carets
{
    public static int CaretError() => Marshal.GetLastPInvokeError();
    public static void SetCaretError(int error) => Marshal.SetLastPInvokeError(error);

    public static int CreateWindowCaret(nint hwnd, nint bitmap, int width, int height) =>
        CreateCaret(new HWND(hwnd), new HBITMAP(bitmap), width, height).Value;
    public static int MoveCaret(int x, int y) => SetCaretPos(x, y).Value;
    // GetCaretPos into a POINT seeded with known values, so a call that writes nothing shows.
    private static POINT position;
    public static int ReadCaretPosition(int seedX, int seedY)
    {
        POINT point = default;
        point.x = seedX;
        point.y = seedY;
        int result = GetCaretPos(&point).Value;
        position = point;
        return result;
    }
    public static int CaretX() => position.x;
    public static int CaretY() => position.y;
    public static int ShowWindowCaret(nint hwnd) => ShowCaret(new HWND(hwnd)).Value;
    public static int HideWindowCaret(nint hwnd) => HideCaret(new HWND(hwnd)).Value;
    public static int DestroyThreadCaret() => DestroyCaret().Value;
    public static uint CaretBlinkTime() => GetCaretBlinkTime();
    public static int DestroyCaretOwner(nint hwnd) => DestroyWindow(new HWND(hwnd)).Value;

    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL CreateCaret(HWND hwnd, HBITMAP bitmap, int width, int height);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL SetCaretPos(int x, int y);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL GetCaretPos(POINT* point);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL ShowCaret(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL HideCaret(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL DestroyCaret();
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern uint GetCaretBlinkTime();
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL DestroyWindow(HWND hwnd);
}

namespace Windows.Win32.Foundation
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        internal int x, y;
    }
}

namespace Windows.Win32.Graphics.Gdi
{
    internal readonly struct HBITMAP
    {
        internal readonly nint Value;
        internal HBITMAP(nint value) => Value = value;
    }
}
