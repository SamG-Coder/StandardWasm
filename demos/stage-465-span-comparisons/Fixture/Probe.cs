using System;
namespace SpanComparisons;

// MemoryExtensions.SequenceEqual, StartsWith and EndsWith over two char spans, which CoreLib's
// Type.FilterNameImpl uses to match a name prefix (#273). Bits: 1 equal, 2 starts with, 4 ends with.
public static unsafe class Probe
{
    private static int Bits(ReadOnlySpan<char> a, ReadOnlySpan<char> b) =>
        (a.SequenceEqual(b) ? 1 : 0) | (a.StartsWith(b) ? 2 : 0) | (a.EndsWith(b) ? 4 : 0);
    public static int Equal() => Bits("Outer+Inner", "Outer+Inner");
    public static int Prefix() => Bits("Outer+Inner", "Outer");
    public static int Suffix() => Bits("Outer+Inner", "Inner");
    public static int Neither() => Bits("Outer+Inner", "uter");
    public static int Longer() => Bits("ab", "abc");
    public static int EmptyRight() => Bits("abc", "");
    public static int BothEmpty() => Bits("", "");
    public static int Slices() => Bits("xxOuterxx".AsSpan(2, 5), "Outer");
    public static int Native()
    {
        Span<char> b = stackalloc char[3];
        b[0] = 'a'; b[1] = 'b'; b[2] = 'c';
        return Bits("zabc", b) * 10 + Bits(b, "ab");
    }
    public static int Ordinal() => Bits("Straße", "STRASSE") + Bits("é", "é") * 10;
}
