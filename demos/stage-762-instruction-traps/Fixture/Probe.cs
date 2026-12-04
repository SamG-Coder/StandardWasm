using System.Runtime.InteropServices;

namespace InstructionTraps
{
    public struct WindowPos { public int X, Y, Width, Height, Flags; }

    // Pack = 2 over an int moves the field: unsupported (decision 0219), so a local of it fails the whole method.
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct Shifted { public ushort Tag; public int Value; }

    public static unsafe class Probe
    {
        static int s_updates;

        static void UpdateBounds(ref WindowPos position) { position.X += 1; position.Y += 2; s_updates++; }

        static void Grow(ref WindowPos position) => position.Width *= 2;

        // WinForms' Control.WmWindowPosChanging shape: the common path reads a native WINDOWPOS; rare branches pass the
        // whole native struct by `ref` (a native address as a managed struct byref, which StandardWasm does not
        // represent). Until commit 1cb265f1 (Stage 813: native addresses passed as `ref int`) they passed `ref` to its int
        // fields, as WinForms does; that now compiles, so the rare operation changed to keep this stage about the trap
        // mechanism.
        public static int Changing(int mode)
        {
            WindowPos* position = stackalloc WindowPos[1];
            position->X = 10;
            position->Y = 20;
            position->Width = 30;
            position->Flags = mode;
            int result = position->X + position->Y * 3;
            if (mode == 7) UpdateBounds(ref *position);
            if (mode == 8) Grow(ref *position);
            return result + position->Flags * 100 + position->X + position->Width + s_updates * 1000;
        }

        static int Whole()
        {
            Shifted value = new Shifted { Tag = 1, Value = 2 };
            return value.Tag + value.Value;
        }

        // A callee unsupported as a whole (a -2 at pc -1) stays decision 0180's method trap.
        public static int CallsWhole(int mode) => mode == 1 ? Whole() : 5;
    }
}
