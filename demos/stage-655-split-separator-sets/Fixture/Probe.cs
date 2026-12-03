using System;

namespace SplitSeparators
{
    // String.Split with more than three separator characters reaches CoreLib's
    // String.MakeSeparatorListAny probabilistic branch: a ProbabilisticMap bloom filter over the
    // separators' low and high bytes, confirmed by an exact search (Stage 655, ProbabilisticMapCalls).
    public static class Probe
    {
        // Hash of every part's characters and lengths, so a missed or extra split shows.
        private static int Hash(string[] parts)
        {
            int hash = parts.Length;
            foreach (string part in parts)
            {
                hash = unchecked(hash * 31 + part.Length);
                foreach (char c in part) hash = unchecked(hash * 31 + c);
            }
            return hash;
        }

        private static readonly char[] Ascii = { ';', ' ', ',', '|' };

        public static int AsciiSeparators() => Hash("a;b c,d|e".Split(Ascii));

        // Adjacent, leading and trailing separators give empty parts.
        public static int EmptyParts() => Hash(";a,,b| |".Split(Ascii));

        public static int RemoveEmpty() => Hash(";a,,b| |".Split(Ascii, StringSplitOptions.RemoveEmptyEntries));

        public static int NoSeparatorPresent() => Hash("plain-text".Split(Ascii));

        // Separators with a non-zero high byte set their high-byte bit instead of bit 0.
        // LS is U+2028, EAcute U+00E9, LStroke U+0141, Euro U+20AC. The strings are built from char arrays:
        // string + char concatenation would call Char.ToString on a local address.
        private const char LS = (char)0x2028, EAcute = (char)0x00e9, LStroke = (char)0x0141, Euro = (char)0x20ac;
        private const char AMacron = (char)0x0101, ACapMacron = (char)0x0100;
        // Separator sets are char[] fields so the calls bind to Split(char[]), not the params-span overload.
        private static readonly char[] Wide = { LS, EAcute, LStroke, ';', Euro };
        private static readonly char[] Shared = { LStroke, ACapMacron, ';', '#' };

        public static int WideSeparators() =>
            Hash(new string(new[] { 'x', LS, 'y', EAcute, 'z', LStroke, 'w', ';', 'v' }).Split(Wide));

        // 'A' (0x41) and LStroke (0x141) share a low byte, and AMacron (0x101) shares the high byte 0x01 with
        // ACapMacron (0x100): the filter passes them, and only the exact search rejects them.
        public static int FilterFalsePositives() =>
            Hash(new string(new[] { 'A', AMacron, 'B', 'A', LStroke, 'C' }).Split(Shared));

        // The count limit stops splitting early.
        public static int CountLimit() => Hash("a;b;c;d;e".Split(Ascii, 3));

        // Only the filter's false positives occur: every candidate passes the bit tests and fails the exact search.
        public static int FalsePositivesOnly() =>
            Hash(new string(new[] { 'A', AMacron, 'B', 'A', 'C' }).Split(Shared));

        // The cases that find no separator, in one entry, so the runner needs one trapping build. They run the
        // lowered Contains on every character without appending to the separator list. Each value is folded in
        // order; the oracle also reports the individual values.
        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { NoSeparatorPresent(), FalsePositivesOnly() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }

        // The cases that find separators. In Edge they reach ValueListBuilder<int>.Append, which fails with a
        // Wasm illegal cast independent of this lowering (G1's ValueListBuilder<int> work), so the runner
        // compiles but does not yet run them.
        public static int Matching()
        {
            int hash = 17;
            foreach (int value in new[] { AsciiSeparators(), EmptyParts(), RemoveEmpty(), WideSeparators(),
                FilterFalsePositives(), CountLimit() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
