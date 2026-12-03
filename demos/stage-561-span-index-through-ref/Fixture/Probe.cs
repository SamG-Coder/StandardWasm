using System;

namespace SpanIndexThroughRef;

// Swarm G1 (#329): span[i] where the index is read through a `ref int`, as in CoreLib's
// ParseNumbers.GrabInts (`ldarga.s s; ldarg.2; ldind.i4; call ReadOnlySpan<char>::get_Item`).
// That site stopped 119 reached WinForms methods.
public static class Probe
{
    // GrabInts' shape: the cursor advances through the caller's ref int.
    private static int GrabDigits(ReadOnlySpan<char> s, ref int i)
    {
        int result = 0;
        while (i < s.Length && s[i] >= '0' && s[i] <= '9')
        {
            result = result * 10 + (s[i] - '0');
            i++;
        }
        return result;
    }

    public static int ParseTwoNumbers()
    {
        int i = 0;
        int first = GrabDigits("4096,17x", ref i);
        int separator = i;
        i++;
        int second = GrabDigits("4096,17x", ref i);
        return first * 1000 + second * 10 + separator + i * 100000;
    }

    public static int ParseEmpty()
    {
        int i = 0;
        return GrabDigits("", ref i) * 10 + i + 3;
    }

    private static void Bump(Span<int> counts, ref int slot, int by)
    {
        counts[slot] += by;
        slot = (slot + 1) % counts.Length;
    }

    // A writable span element addressed through a ref int.
    public static int CountThroughRef()
    {
        var counts = new int[4];
        int slot = 1;
        for (int k = 1; k <= 9; k++) Bump(counts, ref slot, k);
        return ((counts[0] * 31 + counts[1]) * 31 + counts[2]) * 31 + counts[3] + slot * 1000;
    }

    private static int Pick(ReadOnlySpan<char> s, ref int i) => s[i];

    // The index is out of range: the CLR throws IndexOutOfRangeException.
    public static int OutOfRange()
    {
        int i = 5;
        try
        {
            return Pick("abc", ref i);
        }
        catch (IndexOutOfRangeException)
        {
            return -7;
        }
    }
}
