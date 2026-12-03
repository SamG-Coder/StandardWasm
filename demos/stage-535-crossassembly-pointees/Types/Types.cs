using System.Runtime.InteropServices;

namespace CrossAssemblyTypes
{
    // Stage 535 (lane E of #329): Win32 value types defined in a different assembly from the P/Invokes that take pointers to
    // them, as WinForms declares RECT, HANDLE and GpGraphics in System.Private.Windows.Core and uses them from
    // System.Windows.Forms.Primitives and System.Private.Windows.GdiPlus.
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Counter
    {
        public long Value;
    }
}
