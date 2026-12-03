using System;
using System.Runtime.InteropServices;

namespace PointerReceivers
{
    // #401 sweep: CoreLib's Marshal.StructureToPtr calls
    // `RuntimeHelpers.GetMethodTable(structure)->HasInstantiation`, a value-type method whose receiver
    // is an unmanaged pointer (MethodTable*). That is valid but unverifiable IL; StandardWasm cannot
    // give a native address a by-value struct receiver, so the call is unsupported (-2), not
    // malformed (-1). The WinForms trapping build reaches it.
    public struct Cell
    {
        public int Value;
        public int Doubled() => Value * 2;
    }

    [StructLayout(LayoutKind.Sequential)]
    public class Point
    {
        public int X;
        public int Y;
    }

    public static class Probe
    {
        // Control: a value-type method on a value.
        public static int ValueCall()
        {
            var cell = new Cell { Value = 21 };
            return cell.Doubled();
        }

        public static int StructureToPointer()
        {
            IntPtr memory = Marshal.AllocHGlobal(8);
            try
            {
                Marshal.StructureToPtr(new Point { X = 3, Y = 4 }, memory, false);
                return Marshal.ReadInt32(memory) * 10 + Marshal.ReadInt32(memory, 4);
            }
            finally
            {
                Marshal.FreeHGlobal(memory);
            }
        }
    }
}
