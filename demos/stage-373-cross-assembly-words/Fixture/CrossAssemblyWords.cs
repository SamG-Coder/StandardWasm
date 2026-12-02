using System.Runtime.InteropServices;
using Windows.Win32.Foundation;

// Stage 373 (#329 lane C, decision 0107): library B declares user32 entries whose one-word
// values are TypeRefs into library A, as WinForms.Primitives declares its imm32 and comctl32
// entries with BOOL and HWND from System.Private.Windows.Core.
public static unsafe class CrossAssemblyWords
{
    public static int Exists(nint hwnd) => IsWindow(new HWND(hwnd)).Value;
    public static nint Parent(nint hwnd) => (nint)GetParent(new HWND(hwnd)).Value;
    public static nint Send(nint hwnd, uint message, nuint wParam, nint lParam) =>
        SendMessageW(new HWND(hwnd), message, new WPARAM(wParam), new LPARAM(lParam)).Value;
    public static int SavedError() => Marshal.GetLastPInvokeError();
    public static void SetSavedError(int error) => Marshal.SetLastPInvokeError(error);
    public static int RejectStringWord() => Draw(default).Value;

    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL IsWindow(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern HWND GetParent(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern LRESULT SendMessageW(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, EntryPoint = "SetWindowTextW")]
    private static extern BOOL Draw(PCWSTR text);
}
