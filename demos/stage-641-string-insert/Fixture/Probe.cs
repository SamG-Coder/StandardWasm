namespace StringInsert
{
    // CoreLib's String.Insert allocates the result with FastAllocateString and copies three ranges
    // into it with Buffer.Memmove<char> through `ref _firstChar` (FreshStringMoves).
    public static class Probe
    {
        // Hash of every character and the length, so a misplaced or missing range shows.
        private static int Hash(string text)
        {
            int hash = text.Length;
            foreach (char c in text) hash = unchecked(hash * 31 + c);
            return hash;
        }

        public static int InsertMiddle() => Hash("Hello world".Insert(5, ","));
        public static int InsertAtStart() => Hash("world".Insert(0, "hello "));
        public static int InsertAtEnd() => Hash("hello".Insert(5, " world"));
        public static int InsertWide() => Hash("€￮é".Insert(1, "😀"));
        // Returns `value` itself when this is empty, and this when value is empty.
        public static int InsertIntoEmpty() => ReferenceEquals("".Insert(0, Value), Value) ? 1 : 0;
        public static int InsertEmpty() => ReferenceEquals(Value.Insert(2, ""), Value) ? 1 : 0;
        // Each insert's source is the previous fresh result.
        public static int InsertChained() => Hash("ab".Insert(1, "x").Insert(0, "yy").Insert(5, "z").Insert(2, "é"));

        // String.Remove(int, int) builds its result the same way, with two copies.
        public static int RemoveMiddle() => Hash("Hello, world".Remove(5, 1));
        public static int RemoveWide() => Hash("€😀￮".Remove(1, 2));

        // Every case in one entry, so the runner needs one trapping build. Each case's value is folded in
        // order; the oracle also reports the individual values.
        public static int All()
        {
            int all = 17;
            all = unchecked(all * 31 + InsertMiddle());
            all = unchecked(all * 31 + InsertAtStart());
            all = unchecked(all * 31 + InsertAtEnd());
            all = unchecked(all * 31 + InsertWide());
            all = unchecked(all * 31 + InsertIntoEmpty());
            all = unchecked(all * 31 + InsertEmpty());
            all = unchecked(all * 31 + InsertChained());
            all = unchecked(all * 31 + RemoveMiddle());
            all = unchecked(all * 31 + RemoveWide());
            return all;
        }

        private static readonly string Value = "abc";
    }
}
