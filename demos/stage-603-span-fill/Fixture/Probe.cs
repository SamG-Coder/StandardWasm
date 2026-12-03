using System;

namespace SpanFill;

// Swarm G1 (#329): `ldloca span; <value>; call Span<T>.Fill(T)`. CoreLib's Array.Fill<T> and
// StringBuilder.Append(char, int) fill a span this way. Writable byte, bool, char and int spans,
// array-backed or stackalloc'd, and the default span.
public static class Probe
{
    private static int Hash(byte[] values)
    {
        int hash = values.Length;
        for (int i = 0; i < values.Length; i++) hash = hash * 31 + values[i];
        return hash;
    }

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

    public static int FillByteSlice()
    {
        var values = new byte[10];
        for (int i = 0; i < values.Length; i++) values[i] = (byte)(i * 7);
        Span<byte> middle = values;
        middle = middle.Slice(2, 5);
        middle.Fill(0xa5);
        return Hash(values);
    }

    public static int FillBools()
    {
        var flags = new bool[7];
        Span<bool> view = flags;
        view = view.Slice(1, 4);
        view.Fill(true);
        int bits = 0;
        for (int i = 0; i < flags.Length; i++) bits = bits * 2 + (flags[i] ? 1 : 0);
        return bits;
    }

    public static int FillChars()
    {
        var text = new char[11];
        for (int i = 0; i < text.Length; i++) text[i] = (char)('a' + i);
        Span<char> word = text;
        word = word.Slice(6);
        word.Fill('￮');
        return Hash(text);
    }

    public static int FillInts()
    {
        var values = new int[9];
        Span<int> head = values;
        head = head.Slice(0, 5);
        head.Fill(-123456789);
        return Hash(values);
    }

    public static int FillStackBytes()
    {
        Span<byte> buffer = stackalloc byte[12];
        buffer.Fill(1);
        Span<byte> tail = buffer.Slice(8);
        tail.Fill(0xfe);
        int hash = buffer.Length;
        for (int i = 0; i < buffer.Length; i++) hash = hash * 31 + buffer[i];
        return hash;
    }

    public static int FillStackChars()
    {
        Span<char> buffer = stackalloc char[10];
        buffer.Fill('-');
        Span<char> middle = buffer.Slice(3, 4);
        middle.Fill('€');
        int hash = buffer.Length;
        for (int i = 0; i < buffer.Length; i++) hash = hash * 31 + buffer[i];
        return hash;
    }

    public static int FillStackInts()
    {
        Span<int> buffer = stackalloc int[6];
        buffer.Fill(int.MinValue);
        Span<int> last = buffer.Slice(5);
        last.Fill(42);
        int hash = buffer.Length;
        for (int i = 0; i < buffer.Length; i++) hash = hash * 31 + buffer[i];
        return hash;
    }

    public static int FillDefault()
    {
        Span<int> none = default;
        none.Fill(9);
        return none.Length + 1;
    }

    // CoreLib's caller: Array.Fill<byte> fills `new Span<T>(array)`.
    public static int ArrayFill()
    {
        var values = new byte[6];
        Array.Fill(values, (byte)0x3c);
        return Hash(values);
    }
}
