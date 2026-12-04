using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SpanAppends
{
    // StringBuilder.Append(ReadOnlySpan<char>) on the WinForms startup path (#232 rows 818 and 826): it passes
    // `ref MemoryMarshal.GetReference(value)`, a read-only location, to the private Append(ref char, int) and
    // AppendWithExpansion(ref char, int). Both only read through it (Stage 697).
    public static class Probe
    {
        private static int Hash(string text)
        {
            int hash = text.Length;
            foreach (char c in text) hash = unchecked(hash * 31 + c);
            return hash;
        }

        // One and two characters take Append(ref char, int)'s ldind.u2 paths; more take Buffer.Memmove.
        public static int AppendOne() => Hash(new StringBuilder("<").Append("x".AsSpan()).ToString());
        public static int AppendTwo() => Hash(new StringBuilder("<").Append("ab".AsSpan()).ToString());
        public static int AppendSlice() => Hash(new StringBuilder("<").Append("hello, world".AsSpan(3, 5)).ToString());
        public static int AppendEmpty() => Hash(new StringBuilder("<").Append(ReadOnlySpan<char>.Empty).ToString());

        // A capacity of 4 overflows the first chunk, so the tail goes through AppendWithExpansion.
        public static int AppendExpanding()
        {
            var builder = new StringBuilder(4);
            builder.Append("0123456789abcdef".AsSpan());
            builder.Append("ghijklmnopqrstuvwxyz".AsSpan(1));
            return Hash(builder.ToString());
        }

        // The same shape in an ordinary library: a `ref char` parameter that is only read accepts a read-only
        // span's reference; one that is written keeps taking only writable references.
        private static int ReadPair(ref char first, int count) => count < 2 ? first : first * 31 + count;

        private static void WriteFirst(ref char first, char value) { first = value; }

        public static int ReadOnlyReference()
        {
            ReadOnlySpan<char> text = "quiet".AsSpan(1);
            return ReadPair(ref MemoryMarshal.GetReference(text), text.Length);
        }

        public static int WritableReference()
        {
            var buffer = new[] { 'a', 'b', 'c' };
            WriteFirst(ref buffer[0], 'z');
            return ReadPair(ref buffer[0], 1) * 7 + buffer[1];
        }

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { AppendOne(), AppendTwo(), AppendSlice(), AppendEmpty(), AppendExpanding(),
                ReadOnlyReference(), WritableReference() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
