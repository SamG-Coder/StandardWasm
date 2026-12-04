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

        // new ReadOnlySpan<string>(array, start, length) views part of the array (String.JoinCore's form).
        public static int RangeConstructor()
        {
            string[] array = { "a", "bb", "ccc", "dddd" };
            var texts = new ReadOnlySpan<string>(array, 1, 2);
            return Fold(texts) * 10 + new ReadOnlySpan<string>(array, 4, 0).Length;
        }

        // A range past the array throws ArgumentOutOfRangeException; a null array admits only (0, 0).
        public static int RangeChecks()
        {
            string[] array = { "a", "bb" };
            int result = 0;
            try { _ = new ReadOnlySpan<string>(array, 1, 2); } catch (ArgumentOutOfRangeException) { result += 1; }
            try { _ = new ReadOnlySpan<string>(array, 3, 0); } catch (ArgumentOutOfRangeException) { result += 10; }
            try { _ = new ReadOnlySpan<string>(array, -1, 1); } catch (ArgumentOutOfRangeException) { result += 100; }
            string[]? none = null;
            result += new ReadOnlySpan<string>(none, 0, 0).IsEmpty ? 1000 : 0;
            try { _ = new ReadOnlySpan<string>(none, 1, 0); } catch (ArgumentOutOfRangeException) { result += 10000; }
            return result;
        }

        // The same constructor for a value-type element (decision 0211's Span<Range>).
        public static int ValueRangeConstructor()
        {
            var ranges = new Range[] { 1..2, 3..4, 5..6 };
            var middle = new Span<Range>(ranges, 1, 2);
            middle[0] = 7..8;
            return ranges[1].Start.Value * 100 + middle[1].End.Value * 10 + middle.Length;
        }

        // String.Join(string, string[]) and Join(string, string[], int, int) reach JoinCore.
        public static int JoinStrings()
        {
            string[] parts = { "x", "yy", "", "zzz" };
            string all = string.Join(", ", parts);
            string some = string.Join("-", parts, 1, 2);
            return all.Length * 100 + some.Length * 10 + all[3];
        }

        // String.Concat(ReadOnlySpan<string?>): nulls count as empty, one value is returned itself, an empty total
        // is String.Empty.
        public static int ConcatSpans()
        {
            string single = "solo";
            int result = string.Concat(new ReadOnlySpan<string?>(new[] { single })) == (object)single ? 1 : 0;
            result += string.Concat(new ReadOnlySpan<string?>(new[] { "", null })) == (object)string.Empty ? 10 : 0;
            string joined = string.Concat(new ReadOnlySpan<string?>(new[] { "ab", null, "", "cde" }));
            return result + joined.Length * 100 + joined[2] * 1000;
        }

        // A control: five string operands compile to String.Concat(string[]) here (decision 0104's lowering).
        public static int ConcatFive(string a, string b)
        {
            string text = a + "-" + b + "-" + a;
            return text.Length * 1000 + text[2];
        }

        public static int ConcatOperands() => ConcatFive("xy", "z");

        // String.Join's edge cases: nulls count as empty, one value is returned itself, an empty total is
        // String.Empty, and a char separator.
        public static int JoinEdges()
        {
            string single = "solo";
            int result = string.Join(", ", new[] { single }) == (object)single ? 1 : 0;
            result += string.Join(", ", new string[0]) == (object)string.Empty ? 10 : 0;
            result += string.Join("", new[] { "", null, "" }) == (object)string.Empty ? 100 : 0;
            string nulls = string.Join("/", new[] { null, "x", null });
            string chars = string.Join(';', new[] { "ab", "", "c" });
            string wide = string.Join("é😀", new[] { "1", "2" });
            return result + nulls.Length * 1000 + chars.Length * 10000 + wide.Length * 100000 + nulls[1] + chars[2] + wide[2];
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

        // String.Split(char): SplitInternal collects separator positions in a ValueListBuilder<int> over stackalloc.
        public static int SplitChar()
        {
            string[] parts = "a,bb,,ccc".Split(',');
            int hash = parts.Length;
            foreach (string part in parts) hash = unchecked(hash * 31 + part.Length);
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
