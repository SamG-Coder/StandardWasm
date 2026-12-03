using System;

namespace SpanRangeIndex
{
    // C# lowers `span[range]` on a ReadOnlySpan<char>/Span<char> local to: the span's address, the range's
    // evaluation, `dup; get_Length`, Range.Start/End.GetOffset(length), then Slice(start, length).
    // FrameworkName..ctor (CoreLib MethodDef 19845, IL 0x6C) does this with a range read from a Span<Range>.
    public static class Probe
    {
        private static int Hash(ReadOnlySpan<char> text)
        {
            int hash = text.Length;
            foreach (char c in text) hash = unchecked(hash * 31 + c);
            return hash;
        }

        private static Range Middle() => 2..^3;

        // A range held in a local.
        public static int LocalRange()
        {
            ReadOnlySpan<char> text = "framework,version".AsSpan();
            Range range = 3..9;
            return Hash(text[range]);
        }

        // A range returned by a call: its evaluation happens with the span's address already on the stack.
        public static int CalledRange()
        {
            ReadOnlySpan<char> text = "framework,version".AsSpan();
            return Hash(text[Middle()]);
        }

        // From-end indices on both sides.
        public static int FromEndRange()
        {
            ReadOnlySpan<char> text = "framework,version".AsSpan();
            Range range = ^7..^1;
            return Hash(text[range]);
        }

        // The FrameworkName shape: the range is an element of a Span<Range> (decision 0211).
        public static int SpanElementRange()
        {
            ReadOnlySpan<char> text = "alpha,beta".AsSpan();
            Span<Range> ranges = stackalloc Range[2];
            ranges[0] = 0..5;
            ranges[1] = 6..;
            return Hash(text[ranges[0]]) * 7 + Hash(text[ranges[1]]);
        }

        // A writable character span indexed by a range.
        public static int WritableRange()
        {
            Span<char> buffer = stackalloc char[6];
            "abcdef".AsSpan().CopyTo(buffer);
            Span<char> middle = buffer[1..^1];
            middle[0] = 'X';
            return Hash(buffer);
        }

        // Out-of-range: Slice throws ArgumentOutOfRangeException, as on the CLR.
        public static int RangeOutOfBounds()
        {
            ReadOnlySpan<char> text = "abc".AsSpan();
            Range range = 1..5;
            try { return Hash(text[range]); }
            catch (ArgumentOutOfRangeException) { return -1; }
        }
    }
}
