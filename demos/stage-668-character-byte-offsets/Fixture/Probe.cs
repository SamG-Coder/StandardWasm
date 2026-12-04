using System;

namespace CharacterByteOffsets
{
    // String.Equals(a, b, StringComparison.OrdinalIgnoreCase) on short strings runs CoreLib's
    // Ordinal.EqualsIgnoreCase_Scalar. It walks both strings' `ref char` with a byte offset local that starts at
    // IntPtr.Zero and grows by 4, reads two units at a time (ReadUnaligned<uint> over Unsafe.As<char, byte>) and
    // the last unit with ldind.u2, and hands non-ASCII text to the ordinal casing tables. A character location
    // holds an element index, so the compiler must prove every byte offset even (CharacterOffsetProof).
    public static class Probe
    {
        private static int Equal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        public static int EqualEvenLength() => Equal("Hello World!", "hELLO wORLD!");
        public static int EqualOddLength() => Equal("Abc", "aBC");
        public static int DifferAtPair() => Equal("abcd", "abXd");
        public static int DifferAtTail() => Equal("abcde", "abcdX");
        public static int OneUnit() => Equal("q", "Q");
        public static int Empty() => Equal("", "");
        // '@' (0x40) and '`' (0x60) differ only in bit 0x20 but are not letters.
        public static int NotLetters() => Equal("a@", "A`");
        public static int DifferentLengths() => Equal("abc", "abcd");

        // The cases that never read two units at once: no units, one unit, or lengths that differ (String.Equals
        // returns before comparing). Each case folded in order, so one result checks all of them.
        public static int All()
        {
            int bits = 0;
            int[] values = { OneUnit(), Empty(), DifferentLengths() };
            for (int i = 0; i < values.Length; i++) bits |= values[i] << i;
            return bits;
        }

        // Two or more units: EqualsIgnoreCase_Scalar reads them in pairs with ReadUnaligned<uint>(ref As<char, byte>(...)),
        // which is not lowered over character locations yet, so the call reaches the located Unsafe.As trap.
        public static int Pairs() => EqualEvenLength() + EqualOddLength() + DifferAtPair() + DifferAtTail() + NotLetters();
    }
}
