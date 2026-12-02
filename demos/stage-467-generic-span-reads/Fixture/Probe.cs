using System;
using System.Runtime.InteropServices;

namespace GenericSpanReads;

// A generic body reads a ReadOnlySpan<T> element as `call get_Item; ldobj !T`, as CoreLib's
// Any1SearchValues<T, TImpl> constructor reads values[0] with TImpl = short (#273).
internal sealed class Holder<T, TImpl> where TImpl : struct
{
    internal readonly TImpl First;
    internal Holder(ReadOnlySpan<TImpl> values) { First = values[0]; }
}

public static class Probe
{
    private static T At<T>(ReadOnlySpan<T> values, int index) => values[index];

    // Static data spans (RuntimeHelpers.CreateSpan) and MemoryMarshal.Cast<char, short>, as CoreLib builds them.
    private static ReadOnlySpan<int> IntData => new[] { 4, int.MinValue, 7 };
    private static ReadOnlySpan<long> LongData => new[] { 5L, long.MaxValue };

    public static int Chars() => At<char>("xyz", 1);

    public static int Shorts() => At(MemoryMarshal.Cast<char, short>("a耀z"), 1);

    public static int Ints() => At(IntData, 2) + At(IntData, 1) / 1000;

    public static int Longs() => (int)(At(LongData, 1) >> 40);

    public static int GenericClass() => new Holder<char, short>(MemoryMarshal.Cast<char, short>("￴b")).First;

    public static int OutOfRange()
    {
        try { return At(IntData, 3); } catch (IndexOutOfRangeException) { return -1; }
    }
}
