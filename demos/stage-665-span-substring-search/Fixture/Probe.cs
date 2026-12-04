using System;

namespace SpanSubstrings
{
    // MemoryExtensions.IndexOf<char>(ReadOnlySpan<char>, ReadOnlySpan<char>): the ordinal substring search
    // String.MakeSeparatorList uses for string separators (Stage 665, CharacterSpanCompareWasm.IndexOf).
    public static class Probe
    {
        private static int Find(string text, string value) => text.AsSpan().IndexOf(value.AsSpan());

        public static int AtStart() => Find("needle in a haystack", "needle");
        public static int InMiddle() => Find("haystack needle haystack", "needle");
        public static int AtEnd() => Find("haystack needle", "needle");
        public static int Missing() => Find("haystack", "needle");
        public static int EmptyValue() => Find("haystack", "");
        public static int EmptyBoth() => Find("", "");
        public static int LongerValue() => Find("abc", "abcd");
        // A partial match restarts one unit later: "aab" in "aaab" is at 1.
        public static int Overlap() => Find("aaab", "aab");
        public static int Whole() => Find("same", "same");
        // Units above 0x7F and a surrogate pair compare as UTF-16 code units.
        public static int Wide() => Find(new string(new[] { 'x', (char)0x20ac, (char)0xd83d, (char)0xde00, 'y' }),
            new string(new[] { (char)0xd83d, (char)0xde00 }));
        // A slice of the source: the result is relative to the slice.
        public static int Sliced() => "--a--b--".AsSpan(3).IndexOf("--".AsSpan());

        // String.Split with string separators reaches the search through String.MakeSeparatorList.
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

        private static readonly string[] Separators = { "--", "::" };

        public static int SplitStrings() => Hash("a--bb::c--".Split(Separators, StringSplitOptions.None));

        // Every case in one entry, so the runner needs one trapping build. Each value is folded in order; the
        // oracle also reports the individual values.
        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { AtStart(), InMiddle(), AtEnd(), Missing(), EmptyValue(), EmptyBoth(),
                LongerValue(), Overlap(), Whole(), Wide(), Sliced(), SplitStrings() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
