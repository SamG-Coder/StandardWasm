using System;
using System.Globalization;

namespace FloatFormatting;

// #232 (G1b): CoreLib's Number.FormatFloat<TNumber, TChar> builds its NumberBuffer in place over a stackalloc'd digit
// buffer, `new NumberBuffer(NumberBufferKind.FloatingPoint, pDigits, TNumber.NumberBufferLength)`, the length a
// static-abstract member, and Grisu3 reads its cached powers from ReadOnlySpan<short> and ReadOnlySpan<ulong> RVA
// tables. float and double ToString reach it; WinForms formats font sizes and DPI scales.
public static class Probe
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // A checksum of the text: its length and every UTF-16 unit, position-weighted.
    private static int Sum(string text)
    {
        int sum = text.Length;
        for (int i = 0; i < text.Length; i++) sum = unchecked(sum * 31 + text[i]);
        return sum & 0x3fffffff;
    }

    // Shortest round-trip text (Grisu3).
    public static int SingleDefault() =>
        Sum(1.5f.ToString(Invariant)) ^ Sum(8.25f.ToString(Invariant)) * 3 ^ Sum((-0.1f).ToString(Invariant)) * 5 ^
        Sum(9.75f.ToString(Invariant)) * 7 ^ Sum(96f.ToString(Invariant)) * 11 ^ Sum(1.1f.ToString("R", Invariant)) * 13;

    public static int DoubleDefault() =>
        Sum(3.14159.ToString(Invariant)) ^ Sum(0.1.ToString(Invariant)) * 7 ^ Sum(1e20.ToString(Invariant)) * 11 ^
        Sum(123456789.125.ToString(Invariant)) * 13 ^ Sum((1.0 / 3).ToString("R", Invariant)) * 17;

    public static int Exponential() =>
        Sum(0.000123.ToString("E3", Invariant)) ^ Sum(6.02214076e23.ToString("E", Invariant)) * 3;

    public static int Specials() =>
        Sum((-0.0).ToString(Invariant)) ^ Sum(double.NaN.ToString(Invariant)) * 3 ^
        Sum(float.PositiveInfinity.ToString(Invariant)) * 5 ^ Sum(double.NegativeInfinity.ToString(Invariant)) * 7 ^
        Sum(float.MaxValue.ToString(Invariant)) * 11;

    public static int All() =>
        SingleDefault() % 9973 + DoubleDefault() % 9967 * 3 + Exponential() % 9949 * 5 + Specials() % 9941 * 7;
}
