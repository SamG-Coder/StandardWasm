using System;
using System.Runtime.Versioning;

namespace RangeSpans
{
    // FrameworkName..ctor (CoreLib MethodDef 19845) does `Span<Range> ranges = stackalloc Range[4]` and
    // splits its argument with MemoryExtensions.Split(ReadOnlySpan<char>, Span<Range>, char). The cases
    // separate the span's backing (managed array vs. stackalloc) from Split itself.
    public static class Probe
    {
        // Folds each range's start and end offsets.
        private static int Fold(Span<Range> ranges, int count, int length)
        {
            int hash = count;
            for (int i = 0; i < count; i++)
            {
                (int offset, int size) = ranges[i].GetOffsetAndLength(length);
                hash = unchecked(hash * 31 + offset * 7 + size);
            }
            return hash;
        }

        // Range values in a span over a managed array: element stores, reads and Index arithmetic.
        public static int ArrayRanges()
        {
            Span<Range> ranges = new Range[3];
            ranges[0] = new Range(1, 4);
            ranges[1] = 2..^1;
            ranges[2] = ..;
            return Fold(ranges, 3, 10);
        }

        // The same over stackalloc'd memory.
        public static int StackRanges()
        {
            Span<Range> ranges = stackalloc Range[3];
            ranges[0] = new Range(1, 4);
            ranges[1] = 2..^1;
            ranges[2] = ..;
            return Fold(ranges, 3, 10);
        }

        // A stackalloc'd span starts zeroed (default Range is 0..0).
        public static int StackDefault()
        {
            Span<Range> ranges = stackalloc Range[2];
            return Fold(ranges, 2, 5);
        }

        // Reads an element by value (get_Item; ldobj Range) and uses its Index members, as FrameworkName does.
        public static int ReadElement()
        {
            Span<Range> ranges = stackalloc Range[2];
            ranges[1] = 3..^2;
            Range copy = ranges[1];
            ranges[1] = ..1;
            return copy.Start.Value * 100 + copy.End.Value * 10 + (copy.End.IsFromEnd ? 1 : 0) + ranges[1].End.Value * 1000;
        }

        public static int SplitArray()
        {
            const string text = "alpha,beta,,gamma";
            Span<Range> ranges = new Range[4];
            int count = text.AsSpan().Split(ranges, ',');
            return Fold(ranges, count, text.Length);
        }

        public static int SplitStack()
        {
            const string text = "alpha,beta,,gamma";
            Span<Range> ranges = stackalloc Range[4];
            int count = text.AsSpan().Split(ranges, ',');
            return Fold(ranges, count, text.Length);
        }

        // More separators than ranges: the last range keeps the rest.
        public static int SplitOverflow()
        {
            const string text = "a,b,c,d,e";
            Span<Range> ranges = stackalloc Range[3];
            int count = text.AsSpan().Split(ranges, ',');
            return Fold(ranges, count, text.Length);
        }

        // CoreLib's own caller.
        public static int FrameworkNameParse()
        {
            var name = new FrameworkName(".NETFramework,Version=v4.8");
            return name.Version.Major * 100 + name.Version.Minor * 10 + name.Identifier.Length;
        }

        public static int FrameworkNameProfile()
        {
            var name = new FrameworkName(".NETFramework, Version=v4.0, Profile=Client");
            return name.Profile.Length * 1000 + name.Version.Major * 10 + name.Version.Minor;
        }
    }
}
