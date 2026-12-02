using System.Threading;

namespace VolatileAccess;

// Volatile.Read/Write reinterpret the location as a one-field Volatile<T> struct
// (Unsafe.As<int, VolatileInt32>(ref location).Value) and access it with the volatile. prefix.
public static class Probe
{
    private static int counter;
    private static long wide;

    public static int StaticInt()
    {
        Volatile.Write(ref counter, 17);
        return Volatile.Read(ref counter) + counter;
    }

    public static int LocalInt()
    {
        int value = 3;
        Volatile.Write(ref value, Volatile.Read(ref value) * 7);
        return value;
    }

    public static int ArrayElement()
    {
        int[] values = { 1, 2, 3 };
        Volatile.Write(ref values[1], 40);
        return Volatile.Read(ref values[1]) + values[2];
    }

    public static int LongStatic()
    {
        Volatile.Write(ref wide, 1L << 40);
        return (int)(Volatile.Read(ref wide) >> 32);
    }

    public static int BoolAndShortLocals()
    {
        bool set = false;
        short small = -5;
        Volatile.Write(ref set, true);
        Volatile.Write(ref small, (short)(Volatile.Read(ref small) * 3));
        return (Volatile.Read(ref set) ? 1000 : 0) + small;
    }
}
