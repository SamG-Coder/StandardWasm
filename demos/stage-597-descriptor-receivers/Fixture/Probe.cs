using System;
using System.Runtime.InteropServices;

namespace DescriptorReceivers
{
    // #401 sweep: CoreLib's Marshal.DestroyStructure checks `structureType is RuntimeType` and calls
    // RuntimeType.GetUnderlyingNativeHandle on it. StandardWasm represents a Type as a compiler-owned
    // descriptor, not an instance of CoreLib's RuntimeType class layout, so that valid call is
    // unsupported (-2), not malformed (-1). The WinForms trapping build reaches it.
    [StructLayout(LayoutKind.Sequential)]
    public class Point
    {
        public int X;
        public int Y;
    }

    public static class Probe
    {
        // Control: ordinary code in the same library.
        public static int Arithmetic()
        {
            int total = 0;
            for (int i = 1; i <= 6; i++) total += i * i;
            return total;
        }

        public static int DestroyPoint()
        {
            IntPtr memory = Marshal.AllocHGlobal(8);
            try
            {
                Marshal.DestroyStructure(memory, typeof(Point));
                return 5;
            }
            finally
            {
                Marshal.FreeHGlobal(memory);
            }
        }
    }
}
