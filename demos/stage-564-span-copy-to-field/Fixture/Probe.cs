using System;

namespace SpanCopyToField;

// Swarm G1 (#329): `span.CopyTo(this.chars)` where the destination array is a field, as
// StringBuilder(string value, int startIndex, int length, int capacity) copies its first chunk:
// ldloca span; ldarg.0; ldfld m_ChunkChars; call op_Implicit(char[]); call ReadOnlySpan<char>.CopyTo.
// That site stopped 12 reached WinForms methods.
public sealed class Chunk
{
    private readonly char[] chars;
    private int length;

    public Chunk(string value, int start, int count, int capacity)
    {
        chars = new char[capacity];
        ReadOnlySpan<char> source = value.AsSpan(start, count);
        source.CopyTo(chars);
        length = count;
    }

    public int Hash()
    {
        int hash = length;
        for (int i = 0; i < chars.Length; i++) hash = hash * 31 + chars[i];
        return hash;
    }
}

public static class Probe
{
    public static int CopyIntoField() => new Chunk("standard wasm", 9, 4, 6).Hash();

    public static int CopyWholeString() => new Chunk("abc", 0, 3, 3).Hash();

    // The destination is too short: CopyTo throws ArgumentException.
    public static int DestinationTooShort()
    {
        try
        {
            return new Chunk("overflow", 0, 8, 4).Hash();
        }
        catch (ArgumentException)
        {
            return -5;
        }
    }
}
