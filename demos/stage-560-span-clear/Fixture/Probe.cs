using System;

namespace SpanClear;

// Swarm G1 (#329): `ldloca span; call Span<T>.Clear()`. CoreLib's SearchValues.TryGetSingleRange
// clears a Span<bool> that is either stackalloc'd or array-backed, then sliced; that site blocked
// 1,216 reached WinForms methods.
public static class Probe
{
    private static int Hash(ReadOnlySpan<bool> values)
    {
        int hash = values.Length;
        foreach (bool value in values) hash = hash * 31 + (value ? 1 : 0);
        return hash;
    }

    // Arrays and writable spans are hashed through their indexers, so each case
    // isolates Clear from unrelated span conversions.
    private static int Hash(int[] values)
    {
        int hash = values.Length;
        for (int i = 0; i < values.Length; i++) hash = hash * 31 + values[i];
        return hash;
    }

    private static int Hash(char[] values)
    {
        int hash = values.Length;
        for (int i = 0; i < values.Length; i++) hash = hash * 31 + values[i];
        return hash;
    }

    // TryGetSingleRange's shape: a stackalloc'd or array-backed Span<bool>, sliced, then cleared.
    private static int SeenRange(int range)
    {
        Span<bool> seen = range <= 256 ? stackalloc bool[256] : new bool[range];
        for (int i = 0; i < seen.Length; i++) seen[i] = true;
        seen = seen.Slice(0, range);
        seen.Clear();
        int marked = 0;
        for (int i = 0; i < seen.Length; i += 3)
        {
            seen[i] = true;
            marked++;
        }
        return Hash(seen) * 7 + marked;
    }

    public static int ClearStackBools() => SeenRange(40);

    public static int ClearArrayBools() => SeenRange(300);

    public static int ClearIntSlice()
    {
        var values = new int[12];
        for (int i = 0; i < values.Length; i++) values[i] = i * 5 + 1;
        Span<int> middle = values;
        middle = middle.Slice(3, 6);
        middle.Clear();
        return Hash(values);
    }

    public static int ClearStackInts()
    {
        Span<int> values = stackalloc int[9];
        for (int i = 0; i < values.Length; i++) values[i] = i - 4;
        Span<int> tail = values.Slice(5);
        tail.Clear();
        int hash = values.Length;
        for (int i = 0; i < values.Length; i++) hash = hash * 31 + values[i];
        return hash;
    }

    public static int ClearChars()
    {
        var text = new char[13];
        for (int i = 0; i < text.Length; i++) text[i] = (char)('a' + i * 3 % 26);
        Span<char> word = text;
        word = word.Slice(9);
        word.Clear();
        return Hash(text);
    }

    public static int ClearDefault()
    {
        Span<int> empty = default;
        empty.Clear();
        return empty.Length + 17;
    }

    private static int ClearParameter(Span<int> values)
    {
        values.Clear();
        return values.Length;
    }

    // ldarga.s: Clear on a span parameter writes through to the caller's array.
    public static int ClearArgument()
    {
        var values = new int[7];
        for (int i = 0; i < values.Length; i++) values[i] = 100 + i;
        Span<int> all = values;
        int cleared = ClearParameter(all.Slice(2, 3));
        return Hash(values) + cleared;
    }
}
