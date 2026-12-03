using System;
namespace SpanOrdinalCompare;

// MemoryExtensions.SequenceCompareTo<char>: the first differing units' difference (char.CompareTo is
// this - value), else the length difference. CompareInfo.Compare's ordinal path and MemoryExtensions.Equals
// reach it from Type.FilterNameImpl (#273).
public static unsafe class Probe
{
    private static int Cmp(ReadOnlySpan<char> a, ReadOnlySpan<char> b) => a.SequenceCompareTo(b);
    public static int Less() => Cmp("abc", "abd");
    public static int Greater() => Cmp("b", "a");
    public static int Equal() => Cmp("same", "same");
    public static int Shorter() => Cmp("ab", "abcd");
    public static int Longer() => Cmp("abcde", "ab");
    public static int Wide() => Cmp("￿", "a");
    public static int Empty() => Cmp("", "") * 10 + Cmp("", "x");
    public static int Native()
    {
        Span<char> s = stackalloc char[2];
        s[0] = 'q'; s[1] = 'z';
        return Cmp(s, "qa") * 100 + Cmp("q", s);
    }
}
