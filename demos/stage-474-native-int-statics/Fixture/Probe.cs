using System;

namespace NativeIntStatics;

// Sweep of #329: System.Threading.WaitHandle's static constructor,
// `InvalidHandle = new IntPtr(-1)`, was reported as malformed (-1) at its stsfld.
public static class Holder
{
    public static readonly IntPtr Invalid = new IntPtr(-1);
    public static readonly IntPtr Seven = new IntPtr(7);
    public static readonly IntPtr Wide = new IntPtr(0x12345678L);
    public static UIntPtr Unsigned = new UIntPtr(40u);
}

public static class Probe
{
    public static int InvalidHandle() => Holder.Invalid == (IntPtr)(-1) ? (int)Holder.Invalid : 99;
    public static int Constructed() => (int)Holder.Seven * 10 + (int)(uint)Holder.Unsigned;
    public static int FromLong() => (int)Holder.Wide;
}
