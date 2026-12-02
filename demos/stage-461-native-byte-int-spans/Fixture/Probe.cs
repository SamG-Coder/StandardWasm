using System;
namespace NativeSpans;
// Spans over stackalloc memory: native byte and Int32 views (#273), as CoreLib's NumberBuffer
// and NumberToStringFormat create them, plus ReadOnlySpan<char> from a null char[].
public static unsafe class Probe
{
    public static int StackBytes()
    {
        byte* p = stackalloc byte[8];
        var s = new Span<byte>(p, 8);
        for (int i = 0; i < s.Length; i++) s[i] = (byte)(i * 37);
        int h = 0;
        for (int i = 0; i < s.Length; i++) h = h * 31 + s[i];
        return h + s.Slice(2)[1] * 1000;
    }
    public static int StackInts()
    {
        Span<int> s = stackalloc int[4];
        for (int i = 0; i < s.Length; i++) s[i] = i * 100000 - 7;
        ref int third = ref s[2];
        third += 5;
        return s[0] + s[1] + s[2] + s[3] + s.Slice(1)[2];
    }
    public static int ByteOutOfRange()
    {
        byte* p = stackalloc byte[2];
        var s = new Span<byte>(p, 2);
        try { s[2] = 1; return 0; } catch (IndexOutOfRangeException) { return 1; }
    }
    public static int NullCharArray() { ReadOnlySpan<char> s = (char[]?)null; return s.Length + (s.IsEmpty ? 10 : 0); }

    // NumberToStringFormat's growth step: copy a stackalloc Span<int> into a larger int[] and use it.
    public static int GrowInts()
    {
        Span<int> s = stackalloc int[4];
        for (int i = 0; i < s.Length; i++) s[i] = i + 11;
        int[] larger = new int[s.Length * 2];
        s.CopyTo(larger);
        s = larger;
        s[6] = 99;
        int h = s.Length;
        for (int i = 0; i < s.Length; i++) h = h * 31 + s[i];
        return h + larger[6];
    }
    public static int CopyTooShort()
    {
        Span<int> s = stackalloc int[4];
        int[] small = new int[3];
        try { s.CopyTo(small); return 0; } catch (ArgumentException) { return 1; }
    }
}
