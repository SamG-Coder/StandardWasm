using System;
using System.Runtime.InteropServices;

// Stage 802 (#329 lane A): SystemEvents' own LibraryImport stubs spell two hosted Win32 functions with signed types where
// CsWin32 uses unsigned ones: `short RegisterClassW(WNDCLASS*)` (the ATOM is ushort in the SDK) and
// `int PostMessageW(nint, int, nint, nint)` (uint msg, WPARAM). Both now bind to the Win32 host. No window is created:
// the class registration and a thread message are enough. Each check sets one exit-code bit.
internal static unsafe partial class Program
{
    private const int UserMessage = 0x0400 + 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct WNDCLASS
    {
        public int style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public char* lpszMenuName, lpszClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg { public IntPtr Hwnd; public uint Message; public UIntPtr WParam; public IntPtr LParam; public uint Time; public int X, Y; }

    private delegate IntPtr WindowProcedure(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    private static readonly WindowProcedure s_procedure = Procedure;
    private static IntPtr Procedure(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam) => DefWindowProcW(hwnd, message, wParam, lParam);

    [LibraryImport("user32.dll")] private static partial short RegisterClassW(WNDCLASS* windowClass);
    [LibraryImport("user32.dll")] private static partial int PostMessageW(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    [LibraryImport("user32.dll")] private static partial IntPtr DefWindowProcW(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern int PeekMessageW(Msg* message, IntPtr window, uint first, uint last, uint remove);

    [STAThread]
    private static int Main()
    {
        int bits = 0;
        fixed (char* name = "StandardWasm.Stage802")
        {
            var windowClass = new WNDCLASS { lpfnWndProc = Marshal.GetFunctionPointerForDelegate(s_procedure), lpszClassName = name };
            short atom = RegisterClassW(&windowClass);
            if (atom != 0) bits |= 1;
            // Registered class atoms are 0xC000-0xFFFF: as a short they are negative (the low 16 bits sign-extended).
            if (atom < 0) bits |= 2;
        }
        if (PostMessageW(IntPtr.Zero, UserMessage, (IntPtr)7, (IntPtr)9) != 0) bits |= 4;
        Msg message;
        if (PeekMessageW(&message, IntPtr.Zero, UserMessage, UserMessage, 1) != 0 &&
            message.Message == UserMessage && (int)message.WParam == 7 && message.LParam == (IntPtr)9) bits |= 8;
        GC.KeepAlive(s_procedure);
        return bits;
    }
}
