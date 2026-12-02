using System;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 370 (#329 lane C, decision 0107): the thread message pump with the CsWin32 shapes
// WinForms uses. HWND, BOOL, WPARAM, LPARAM and LRESULT are one-word wrapper structs passed by
// value, and MSG is passed by pointer. None of these entries has a dedicated compiler binding.
public static unsafe class MessagePump
{
    // The last retrieved message. Each call copies it into a native-frame local and passes
    // &local, as WinForms passes its MSG locals.
    private static MSG current;

    public static nint CurrentWindow() => current.hwnd;
    public static uint CurrentMessage() => current.message;
    public static nuint CurrentWParam() => current.wParam;
    public static nint CurrentLParam() => current.lParam;
    public static void SetCurrent(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        current.hwnd = hwnd;
        current.message = message;
        current.wParam = wParam;
        current.lParam = lParam;
    }

    public static int Get(nint hwnd, uint minimum, uint maximum)
    {
        MSG message = current;
        int result = GetMessageW(&message, new HWND(hwnd), minimum, maximum).Value;
        current = message;
        return result;
    }

    public static int PeekCurrent(nint hwnd, uint minimum, uint maximum, uint flags)
    {
        MSG message = current;
        int result = PeekMessageW(&message, hwnd, minimum, maximum, flags);
        current = message;
        return result;
    }

    public static int Translate()
    {
        MSG message = current;
        return TranslateMessage(&message).Value;
    }

    public static nint Dispatch()
    {
        MSG message = current;
        return DispatchMessageW(&message).Value;
    }

    public static nint Send(nint hwnd, uint message, nuint wParam, nint lParam) =>
        SendMessageW(new HWND(hwnd), message, new WPARAM(wParam), new LPARAM(lParam)).Value;
    // The same entry declared with plain words, the form of hand-written P/Invokes.
    public static nint SendWords(nint hwnd, uint message, nuint wParam, nint lParam) =>
        SendWordsW(hwnd, message, wParam, lParam);
    public static void Quit(int code) => PostQuitMessage(code);

    // The loop Application.Run runs: GetMessage until WM_QUIT, translating and dispatching.
    // Returns the dispatched count, or -1 - count after a GetMessage failure.
    public static int Pump()
    {
        MSG message = default;
        int count = 0;
        while (true)
        {
            int result = GetMessageW(&message, default, 0, 0).Value;
            if (result <= 0)
            {
                current = message;
                return result == 0 ? count : -1 - count;
            }
            TranslateMessage(&message);
            DispatchMessageW(&message);
            count++;
        }
    }

    // A nested loop inside a window procedure, as modal loops run: remove and dispatch one message.
    public static int PeekDispatch()
    {
        MSG message = default;
        if (PeekMessageW(&message, 0, 0, 0, 1) == 0) return 0;
        DispatchMessageW(&message);
        return 1;
    }

    public static int SystemError() => Marshal.GetLastSystemError();
    public static void SetSystemError(int error) => Marshal.SetLastSystemError(error);

    public static int MissingEntry()
    {
        try
        {
            return LockWorkStation().Value;
        }
        catch (EntryPointNotFoundException)
        {
            return -7;
        }
    }

    // Located diagnostics: a two-word struct by value, and a wrong pointee on an entry with a
    // dedicated binding.
    public static nint RejectPointValue() => WindowFromPoint(new POINT { x = 1, y = 2 }).Value;
    public static int RejectWrongPeek(nint address) => WrongPeek((int*)address, default, 0, 0, 0).Value;

    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int PeekMessageW(MSG* message, nint hwnd, uint minimum, uint maximum, uint flags);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL GetMessageW(MSG* message, HWND hwnd, uint minimum, uint maximum);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL TranslateMessage(MSG* message);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT DispatchMessageW(MSG* message);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern LRESULT SendMessageW(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, EntryPoint = "SendMessageW")]
    private static extern nint SendWordsW(nint hwnd, uint message, nuint wParam, nint lParam);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern void PostQuitMessage(int code);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL LockWorkStation();
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern HWND WindowFromPoint(POINT point);
    [DllImport("USER32.dll", ExactSpelling = true, EntryPoint = "PeekMessageW")]
    private static extern BOOL WrongPeek(int* message, HWND hwnd, uint minimum, uint maximum, uint flags);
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
    internal struct POINT
    {
        internal int x, y;
    }
}
