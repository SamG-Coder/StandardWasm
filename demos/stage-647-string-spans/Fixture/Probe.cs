using System;

namespace StringSpans
{
    // MemoryExtensions.Split(ReadOnlySpan<char>, Span<Range>, char, StringSplitOptions) (CoreLib MethodDef 6685)
    // starts with a default ReadOnlySpan<string> that it passes to SplitCore (#593). The first cases use
    // ReadOnlySpan<string> on its own; the last ones reach it through CoreLib's callers.
    public static class Probe
    {
        // Sums the lengths of the elements, weighted by position.
        private static int Fold(ReadOnlySpan<string> texts)
        {
            int hash = texts.Length;
            for (int i = 0; i < texts.Length; i++)
                hash = unchecked(hash * 31 + texts[i].Length * 7 + texts[i][0]);
            return hash;
        }

        // `default` is the empty span.
        public static int DefaultEmpty()
        {
            ReadOnlySpan<string> texts = default;
            return texts.Length * 100 + (texts.IsEmpty ? 1 : 0);
        }

        // A span over a string[] reads its elements.
        public static int OverArray()
        {
            ReadOnlySpan<string> texts = new[] { "alpha", "be", "gam" };
            return Fold(texts);
        }

        // Slices read the same elements at an offset.
        public static int Slices()
        {
            ReadOnlySpan<string> texts = new[] { "one", "two", "three", "four" };
            return Fold(texts.Slice(1)) * 3 + Fold(texts.Slice(1, 2));
        }

        // An element read is a reference to the array's current element.
        public static int SeesArrayStores()
        {
            string[] array = { "x", "yy" };
            ReadOnlySpan<string> texts = array;
            array[1] = "zzz";
            return texts[1].Length;
        }

        // A null string[] converts to the empty span.
        public static int NullArray()
        {
            string[]? array = null;
            ReadOnlySpan<string> texts = array;
            return texts.Length + (texts.IsEmpty ? 5 : 0);
        }

        // An index outside the span throws IndexOutOfRangeException.
        public static int OutOfRange()
        {
            ReadOnlySpan<string> texts = new[] { "a" };
            try
            {
                return texts[1].Length;
            }
            catch (IndexOutOfRangeException)
            {
                return 77;
            }
        }

        // CoreLib's caller: the char overload passes a default ReadOnlySpan<string> to SplitCore.
        public static int SplitRanges()
        {
            const string text = "alpha,beta,,gamma";
            Span<Range> ranges = stackalloc Range[4];
            int count = text.AsSpan().Split(ranges, ',');
            int hash = count;
            for (int i = 0; i < count; i++)
            {
                (int offset, int size) = ranges[i].GetOffsetAndLength(text.Length);
                hash = unchecked(hash * 31 + offset * 7 + size);
            }
            return hash;
        }

        // String.Split with string separators views them as a ReadOnlySpan<string>.
        public static int SplitStrings()
        {
            string[] parts = "a--bb::c--".Split(new[] { "--", "::" }, StringSplitOptions.None);
            int hash = parts.Length;
            foreach (string part in parts) hash = unchecked(hash * 31 + part.Length);
            return hash;
        }
    }
}
