using System.Runtime.InteropServices;
using Windows.Win32.Foundation;

// Stage 372 (#329 lane C): SetTimer and KillTimer with WinForms' CsWin32 declarations. TIMERPROC
// is an unmanaged function pointer; WinForms passes null and handles WM_TIMER in its window
// procedure, so the fixture does the same.
public static unsafe class WindowTimers
{
    public static nuint Set(nint hwnd, nuint id, uint elapse) => SetTimer(new HWND(hwnd), id, elapse, null);
    public static int Kill(nint hwnd, nuint id) => KillTimer(new HWND(hwnd), id).Value;

    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern nuint SetTimer(HWND hwnd, nuint id, uint elapse,
        delegate* unmanaged[Stdcall]<HWND, uint, nuint, uint, void> procedure);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL KillTimer(HWND hwnd, nuint id);
}
