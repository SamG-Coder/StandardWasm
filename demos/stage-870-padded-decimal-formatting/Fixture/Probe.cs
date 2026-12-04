using System;

namespace PaddedDecimal
{
    // Integers formatted with a precision ("D3") into a span reach Number.TryUInt32ToDecStr<char>(value, digits, span, out
    // written) or its ulong twin, which pins the span and writes the digits through a pointer (#232, @0x22; Stage 870).
    public static class Probe
    {
        private static int Hash(ReadOnlySpan<char> text)
        {
            int hash = text.Length;
            foreach (char c in text) hash = unchecked(hash * 31 + c);
            return hash;
        }

        private static int Format(int value, string format, int size)
        {
            Span<char> buffer = stackalloc char[size];
            bool ok = value.TryFormat(buffer, out int written, format);
            return (ok ? 1 : 0) + written * 10 + Hash(buffer.Slice(0, written)) * 100;
        }

        public static int TryFormatPadded() => Format(5, "D3", 8) ^ Format(42, "D8", 8) * 3 ^ Format(123456, "D2", 8) * 7 ^ Format(0, "D4", 8) * 11;

        // Too short for the padded text: false, nothing written.
        public static int TryFormatShort() => Format(7, "D5", 4) + Format(12345, "D3", 4) * 1000;

        public static int Interpolated() => Hash($"{5:D3}-{1234:D2}-{0:D1}");

        public static int WideValues()
        {
            Span<char> buffer = stackalloc char[24];
            bool ok = ulong.MaxValue.TryFormat(buffer, out int written, "D22");
            bool small = 9UL.TryFormat(buffer.Slice(written), out int more, "D3");
            return Hash(buffer.Slice(0, written + more)) + (ok ? 1 : 0) + (small ? 2 : 0);
        }

        // Interpolated is in the oracle but not in All: DefaultInterpolatedStringHandler.AppendFormatted<T> dispatches
        // `constrained. !!0 callvirt ISpanFormattable.TryFormat`, a separate row.
        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { TryFormatPadded(), TryFormatShort(), WideValues() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
