using System.Runtime.InteropServices;

// Stage 411 (#354, lane E of #329, decision 0122): the IMM32 input-context entries WinForms reaches,
// called on real (hidden) windows of the launch's GUI thread. Each export forwards one call; the
// saved P/Invoke error carries the call's last error. The oracle and the Edge replay drive them.
public static unsafe class ImmContexts
{
    [DllImport("IMM32.dll", ExactSpelling = true, SetLastError = true)] private static extern nint ImmGetContext(nint window);
    [DllImport("IMM32.dll", ExactSpelling = true, SetLastError = true)] private static extern int ImmReleaseContext(nint window, nint context);
    [DllImport("IMM32.dll", ExactSpelling = true, SetLastError = true)] private static extern nint ImmCreateContext();
    [DllImport("IMM32.dll", ExactSpelling = true, SetLastError = true)] private static extern int ImmDestroyContext(nint context);
    [DllImport("IMM32.dll", ExactSpelling = true, SetLastError = true)] private static extern nint ImmAssociateContext(nint window, nint context);
    [DllImport("IMM32.dll", ExactSpelling = true, SetLastError = true)] private static extern int ImmGetOpenStatus(nint context);
    [DllImport("IMM32.dll", ExactSpelling = true, SetLastError = true)] private static extern int ImmSetOpenStatus(nint context, int open);
    [DllImport("IMM32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int ImmGetConversionStatus(nint context, int* conversion, int* sentence);
    [DllImport("IMM32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int ImmSetConversionStatus(nint context, int conversion, int sentence);
    [DllImport("IMM32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int ImmNotifyIME(nint context, int action, int index, int value);

    public static int SavedError() => Marshal.GetLastPInvokeError();
    public static void SetSavedError(int error) => Marshal.SetLastPInvokeError(error);

    public static nint Get(nint window) => ImmGetContext(window);
    public static int Release(nint window, nint context) => ImmReleaseContext(window, context);
    public static nint Create() => ImmCreateContext();
    public static int Destroy(nint context) => ImmDestroyContext(context);
    public static nint Associate(nint window, nint context) => ImmAssociateContext(window, context);
    public static int GetOpen(nint context) => ImmGetOpenStatus(context);
    public static int SetOpen(nint context, int open) => ImmSetOpenStatus(context, open);
    public static int SetConversion(nint context, int conversion, int sentence) => ImmSetConversionStatus(context, conversion, sentence);
    public static int Notify(nint context, int action, int index) => ImmNotifyIME(context, action, index, 0);

    // The BOOL in bits 0-3, the conversion mode in bits 4-15 and the sentence mode in bits 16-27.
    // Both outputs start at 0xfff, so an untouched output reads back as 0xfff.
    public static int GetConversion(nint context)
    {
        int conversion = 0xfff, sentence = 0xfff;
        int result = ImmGetConversionStatus(context, &conversion, &sentence);
        return result | (conversion & 0xfff) << 4 | (sentence & 0xfff) << 16;
    }
}
