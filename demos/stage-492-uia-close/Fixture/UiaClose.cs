using System.Runtime.InteropServices;

// Stage 492 (lane E of #329, decision 0156): the UI Automation entries lane F's interaction capture (#474) shows WinForms
// binding when a window closes: UiaReturnRawElementProvider, UiaDisconnectProvider and UiaHostProviderFromHwnd.
// UiaRaiseAutomationPropertyChangedEvent takes two VARIANTs by value, which the compiler doesn't lower across a native import
// yet (decision 0107), so its recorded answer is checked on the host directly. Each export forwards one probe; the oracle and the Edge replay drive
// them in a fixed script on a hidden window.
public static unsafe class UiaClose
{
    [DllImport("UIAutomationCore.dll", ExactSpelling = true)]
    private static extern nint UiaReturnRawElementProvider(nint window, nint wParam, nint lParam, nint provider);
    [DllImport("UIAutomationCore.dll", ExactSpelling = true)]
    private static extern int UiaDisconnectProvider(nint provider);
    [DllImport("UIAutomationCore.dll", ExactSpelling = true)]
    private static extern int UiaHostProviderFromHwnd(nint window, nint* provider);

    // UiaReturnRawElementProvider(window, wParam, lParam, NULL): what WinForms calls to release a window's provider when it
    // closes (wParam 0, lParam 0) and to answer WM_GETOBJECT for UiaRootObjectId (lParam -25) without one.
    public static int ReturnProvider(nint window, int lParam) => (int)UiaReturnRawElementProvider(window, 0, lParam, 0);

    public static int DisconnectNull() => UiaDisconnectProvider(0);

    // UiaHostProviderFromHwnd(window, &provider) for window 0, with 0x1000 flipped when the output was cleared; and with a null
    // output.
    public static int HostProvider(nint window, int withOutput)
    {
        nint provider = 0x5555;
        int hr = UiaHostProviderFromHwnd(window, withOutput != 0 ? &provider : null);
        return withOutput != 0 && provider == 0 ? hr ^ 0x1000 : hr;
    }
}
