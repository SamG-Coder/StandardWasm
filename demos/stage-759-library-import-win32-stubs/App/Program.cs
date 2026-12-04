using System;
using System.Runtime.InteropServices;

// Stage 759 (#329 lane A): LibraryImport stubs of Win32 functions the host already implements. The declarations copy
// Microsoft.Win32.SystemEvents' spelling: lowercase "kernel32.dll" / "user32.dll" (CsWin32 writes "KERNEL32.dll"),
// UTF-16 string marshalling, SetLastError, and signed int where the SDK says DWORD. Each kernel sets one exit-code bit.
internal static partial class Program
{
    private const int InvalidWindowHandle = 1400;

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial IntPtr GetModuleHandle(string moduleName);

    [LibraryImport("kernel32.dll")]
    private static partial int GetCurrentThreadId();

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int RegisterWindowMessage(string message);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial int GetWindowThreadProcessId(IntPtr hWnd, out int processId);

    private static int Kind(Exception e) =>
        e is DllNotFoundException ? 4 : e is EntryPointNotFoundException ? 5 : e is NotSupportedException ? 6 :
        e is InvalidProgramException ? 7 : e is MarshalDirectiveException ? 8 : e is NullReferenceException ? 9 : 11;

    private static int Kernels()
    {
        int bits = 0;
        // The process's own module handle (SystemEvents passes null to name its window class's instance).
        if (GetModuleHandle(null) != IntPtr.Zero) bits |= 1;
        if (GetCurrentThreadId() != 0) bits |= 2;
        // Registered messages occupy 0xC000 through 0xFFFF, and the same name yields the same message.
        int message = RegisterWindowMessage("StandardWasm.Stage759");
        if (message >= 0xC000 && message <= 0xFFFF && RegisterWindowMessage("StandardWasm.Stage759") == message) bits |= 4;
        // A null window has no owner: 0, and ERROR_INVALID_WINDOW_HANDLE through SetLastError. (The out value on
        // failure is undocumented, so it is not compared.)
        int process;
        Marshal.SetLastPInvokeError(0);
        if (GetWindowThreadProcessId(IntPtr.Zero, out process) == 0 &&
            Marshal.GetLastPInvokeError() == InvalidWindowHandle) bits |= 8;
        return bits;
    }

    [STAThread]
    private static int Main()
    {
        try { return Kernels(); }
        catch (Exception e) { return 100 + Kind(e); }
    }
}
