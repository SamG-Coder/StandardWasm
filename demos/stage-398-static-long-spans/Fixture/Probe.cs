using System;
using System.Numerics;
namespace StaticLongSpans;

// #273: ReadOnlySpan<long> over static data (RuntimeHelpers.CreateSpan<long>), read with a constant
// index, a post-incremented index local, and an index from a static call such as
// BitOperations.Log2, the shapes CoreLib's FormattingHelpers.CountDigits and
// Number.ParseFormatSpecifier use. Results are folded to int for comparison.
public static class Probe
{
    private static ReadOnlySpan<long> Table => new long[] { 1, -2, 4294967296, long.MinValue, long.MaxValue, 9 };
    private static int Fold(long x) => (int)(x ^ (x >> 32));
    public static int Indexed() => Fold(Table[2] + Table[5]);
    public static int Extremes() => Fold(Table[3] / 2 + Table[4] % 1000);
    public static int Length() => Table.Length;
    private static long ByLog2(uint value) => Table[BitOperations.Log2(value)];
    public static int Log2Small() => Fold(ByLog2(8));
    public static int Log2Large() => Fold(ByLog2(uint.MaxValue >> 27));
    public static int PostIncrement()
    {
        ReadOnlySpan<long> table = Table;
        int i = 1; long sum = 0;
        while (i < table.Length) sum += table[i++] & 0xff;
        return Fold(sum * 10 + i);
    }
    public static int PostDecrement() { ReadOnlySpan<char> s = "abcd"; int i = 3; int a = s[i--]; return a * 10 + i + s[i]; }
    public static int OutOfRange() { try { return Fold(Table[6]); } catch (IndexOutOfRangeException) { return -77; } }
}
