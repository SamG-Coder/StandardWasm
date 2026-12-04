using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DigitTables
{
    // ulong.ToString() counts digits with FormattingHelpers.CountDigits(ulong), which reads a ulong RVA table as
    // Unsafe.Add(ref MemoryMarshal.GetReference(RuntimeHelpers.CreateSpan<ulong>(field)), index) (#232, @0x1f; Stage 722).
    public static class Probe
    {
        private static int Hash(string text)
        {
            int hash = text.Length;
            foreach (char c in text) hash = unchecked(hash * 31 + c);
            return hash;
        }

        public static int FormatLarge() => Hash(ulong.MaxValue.ToString()) ^ Hash(12345678901234567890UL.ToString()) * 3;
        public static int FormatSmall() => Hash(0UL.ToString()) ^ Hash(9UL.ToString()) * 5 ^ Hash(10UL.ToString()) * 7;
        public static int FormatPowers()
        {
            int hash = 0;
            for (int bits = 0; bits < 64; bits += 7) hash = unchecked(hash * 31 + Hash((1UL << bits).ToString()));
            return hash;
        }

        // The same table read in an ordinary library: the constant table becomes CreateSpan<ulong> straight before
        // GetReference, as in CountDigits.
        public static int LibraryTable()
        {
            ulong sum = 0;
            for (nint i = 0; i < 5; i++)
                sum += Unsafe.Add(ref MemoryMarshal.GetReference((ReadOnlySpan<ulong>)new ulong[] { 1, 10, 100, 1000, 10000000000000000000UL }), i)
                    % 1000003UL;
            return (int)sum;
        }

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { FormatLarge(), FormatSmall(), FormatPowers(), LibraryTable() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
