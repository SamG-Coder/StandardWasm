using System;

namespace ArrayReverse;

// Lane A's finds on #486: Array.Reverse(int[]) threw at run time, and Array.ConstrainedCopy over a
// uint[] was reported as malformed (-1).
public static class Probe
{
    private static int Hash<T>(T[] values, Func<T, int> word)
    {
        int hash = values.Length;
        foreach (T value in values) hash = hash * 31 + word(value);
        return hash;
    }

    private static int[] Ints(int count)
    {
        var values = new int[count];
        for (int i = 0; i < count; i++) values[i] = i * 7 - 20;
        return values;
    }

    public static int ReverseInts()
    {
        int[] values = Ints(37);
        Array.Reverse(values);
        return Hash(values, v => v);
    }

    public static int ReverseChars()
    {
        var values = new char[33];
        for (int i = 0; i < values.Length; i++) values[i] = (char)('A' + i * 5 % 58);
        Array.Reverse(values);
        return Hash(values, v => v);
    }

    public static int ReverseBytes()
    {
        var values = new byte[45];
        for (int i = 0; i < values.Length; i++) values[i] = (byte)(i * 11);
        Array.Reverse(values);
        return Hash(values, v => v);
    }

    public static int ReverseLongs()
    {
        var values = new long[9];
        for (int i = 0; i < values.Length; i++) values[i] = (long)i << 33 | (uint)i;
        Array.Reverse(values);
        return Hash(values, v => (int)(v >> 33) * 100 + (int)v);
    }

    public static int ReverseRange()
    {
        int[] values = Ints(20);
        Array.Reverse(values, 3, 11);
        return Hash(values, v => v);
    }

    public static int ConstrainedCopyUInts()
    {
        uint[] source = { 1, 2, 3, 4, 5, 6 }, destination = new uint[8];
        Array.ConstrainedCopy(source, 1, destination, 2, 4);
        return Hash(destination, v => (int)v);
    }
}
