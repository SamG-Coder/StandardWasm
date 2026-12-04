using System;

namespace OrdinalPins
{
    // String.CompareOrdinal(string, string) on strings with the same first character reaches CoreLib's
    // String.CompareOrdinalHelper, which pins both strings before storing the first pointer and copies the second
    // (`char* a = ap; char* b = bp`), then reads two and four characters at a time (#232, @0x18; Stage 721).
    public static class Probe
    {
        private const string Alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJ";

        private static int Sign(int value) => value < 0 ? -1 : value > 0 ? 1 : 0;

        private static string Change(int index, string value) =>
            Alphabet.Substring(0, index) + value + Alphabet.Substring(index + 1);

        public static int EarlyDifference() =>
            Sign(string.CompareOrdinal(Alphabet, Change(1, "z"))) * 100 + string.CompareOrdinal(Change(2, "a"), Alphabet) * 10 +
            Sign(string.CompareOrdinal(Alphabet, Change(5, "~")));

        public static int LateDifference() =>
            string.CompareOrdinal(Alphabet, Change(13, "N")) + string.CompareOrdinal(Change(30, "e"), Alphabet) * 1000 +
            Sign(string.CompareOrdinal(Alphabet, Change(35, "K"))) * 7;

        public static int Prefixes() =>
            string.CompareOrdinal("abc", Alphabet) * 100 + string.CompareOrdinal(Alphabet, Alphabet.Substring(0, 13)) +
            Sign(string.CompareOrdinal("a", "ab")) * 10000;

        public static int EqualCopies() => string.CompareOrdinal(Alphabet, "ab" + Alphabet.Substring(2)) + 5;

        // The same shape in an ordinary library: two fixed strings whose pointers are copied and advanced.
        private static unsafe int Compare(string left, string right)
        {
            int length = Math.Min(left.Length, right.Length);
            fixed (char* leftStart = left)
            fixed (char* rightStart = right)
            {
                char* a = leftStart;
                char* b = rightStart;
                while (length != 0)
                {
                    if (*a != *b) return *a - *b;
                    a++;
                    b++;
                    length--;
                }
            }
            return left.Length - right.Length;
        }

        public static int LibraryPins() =>
            Compare("pinned", "pinner") * 100 + Compare("same", "same") * 10 + Sign(Compare("short", "shorter"));

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { EarlyDifference(), LateDifference(), Prefixes(), EqualCopies(), LibraryPins() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
