using System;

namespace SpanTryCopy
{
    public static class Kernels
    {
        private static int Hash(Span<char> buffer, int count)
        {
            int hash = 17;
            for (int i = 0; i < count; i++) hash = hash * 31 + buffer[i];
            return hash;
        }

        // CoreLib's CultureData.NormalizeCultureName: a name copied into a stackalloc buffer, then an optional
        // ReadOnlySpan<char> extension appended with TryCopyTo into buffer.Slice(count).
        private static int Normalize(string name, ReadOnlySpan<char> extension)
        {
            Span<char> buffer = stackalloc char[32];
            int count = 0;
            foreach (char c in name) buffer[count++] = c;
            if (!extension.IsEmpty && extension.TryCopyTo(buffer.Slice(count))) count += extension.Length;
            return Hash(buffer, count) ^ count;
        }

        public static int NormalizeWithExtension() => Normalize("en-US", "@calendar=japanese".AsSpan());

        public static int NormalizeWithoutExtension() => Normalize("en-US", ReadOnlySpan<char>.Empty);

        // A source longer than the destination: TryCopyTo returns false and copies nothing.
        public static int TooShort()
        {
            Span<char> buffer = stackalloc char[4];
            buffer[0] = 'x';
            ReadOnlySpan<char> source = "abcdef".AsSpan();
            bool copied = source.TryCopyTo(buffer.Slice(1));
            return (copied ? 1000 : 0) + buffer[0] + buffer[1];
        }

        // The source exactly fills the remaining slice.
        public static int ExactFit()
        {
            Span<char> buffer = stackalloc char[6];
            ReadOnlySpan<char> source = "abcd".AsSpan();
            bool copied = source.TryCopyTo(buffer.Slice(2));
            return (copied ? 1000 : 0) + Hash(buffer, 6);
        }

        // TryCopyTo into the whole frame span, without a Slice.
        public static int WholeDestination()
        {
            Span<char> buffer = stackalloc char[3];
            return "hi".AsSpan().TryCopyTo(buffer) ? buffer[0] * 256 + buffer[1] : -1;
        }

        // CopyTo into a slice, and its ArgumentException when the source does not fit.
        public static int CopyToSlice()
        {
            Span<char> buffer = stackalloc char[8];
            int count = 3;
            "xyz".AsSpan().CopyTo(buffer.Slice(count));
            return Hash(buffer, 6);
        }

        public static int CopyToTooShort()
        {
            Span<char> buffer = stackalloc char[4];
            int count = 2;
            try
            {
                "xyz".AsSpan().CopyTo(buffer.Slice(count));
                return 1;
            }
            catch (ArgumentException) { return -7; }
        }

        // Overlapping source and destination in one buffer: TryCopyTo copies as if through a temporary (memmove),
        // forward and backward.
        public static int OverlapForward()
        {
            Span<char> buffer = stackalloc char[6];
            "abcdef".AsSpan().CopyTo(buffer);
            bool copied = buffer.Slice(0, 4).TryCopyTo(buffer.Slice(2));
            return (copied ? 1000 : 0) + Hash(buffer, 6);
        }

        public static int OverlapBackward()
        {
            Span<char> buffer = stackalloc char[6];
            "abcdef".AsSpan().CopyTo(buffer);
            bool copied = buffer.Slice(2, 4).TryCopyTo(buffer);
            return (copied ? 1000 : 0) + Hash(buffer, 6);
        }

        // An overlapping source that does not fit: false, and the buffer is unchanged.
        public static int OverlapTooShort()
        {
            Span<char> buffer = stackalloc char[6];
            "abcdef".AsSpan().CopyTo(buffer);
            bool copied = buffer.Slice(0, 5).TryCopyTo(buffer.Slice(2));
            return (copied ? 1000 : 0) + Hash(buffer, 6);
        }

        // A managed destination: TryCopyTo into a char array.
        public static int ArrayDestination()
        {
            var target = new char[4];
            return "q".AsSpan().TryCopyTo(target) ? target[0] : -1;
        }
    }
}
