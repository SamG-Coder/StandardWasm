using System;
using System.Text;

namespace Utf8EncoderPins;

// UTF8Encoding's array and string overloads pin their arguments (`fixed`) around GetByteCountCommon/GetBytesCommon
// (#232 startup rows 558, 566).
public static class Probe
{
    static readonly char[] Text = { 'h', 'é', 'l', 'l', 'o', ' ', '€', '!' };

    static int Hash(byte[] bytes, int count)
    {
        int hash = count;
        for (int i = 0; i < count; i++) hash = unchecked(hash * 31 + bytes[i]);
        return hash;
    }

    public static int CountChars() => Encoding.UTF8.GetByteCount(Text) * 100 + Encoding.UTF8.GetByteCount(Text, 1, 3);

    public static int CountString() => Encoding.UTF8.GetByteCount(new string(Text));

    public static int BytesFromChars()
    {
        var bytes = new byte[32];
        int count = Encoding.UTF8.GetBytes(Text, 0, Text.Length, bytes, 2);
        return Hash(bytes, count + 2);
    }

    public static int BytesFromString()
    {
        var bytes = new byte[32];
        int count = Encoding.UTF8.GetBytes(new string(Text), 1, 6, bytes, 0);
        return Hash(bytes, count);
    }

    public static int BytesFromSpan()
    {
        Span<byte> bytes = stackalloc byte[32];
        int count = Encoding.UTF8.GetBytes(Text.AsSpan(), bytes);
        return count * 1000 + bytes[1] + bytes[count - 1];
    }

    public static int BytesArray() => Hash(Encoding.UTF8.GetBytes(Text), Encoding.UTF8.GetBytes(Text).Length);

    // One trapping build covers every case (strict builds stop in the argument-exception path; see verify.mjs).
    public static int All() =>
        unchecked(((((CountChars() * 31 + CountString()) * 31 + BytesFromChars()) * 31 + BytesFromString()) * 31 +
            BytesFromSpan()) * 31 + BytesArray());
}
