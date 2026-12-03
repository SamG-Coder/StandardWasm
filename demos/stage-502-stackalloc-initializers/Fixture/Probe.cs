using System;

namespace StackallocInitializers
{
    // Each case folds the initialized stack block into one Int32, so a wrong byte changes the result.
    public static class Probe
    {
        private static int Fold(ReadOnlySpan<byte> bytes)
        {
            int hash = bytes.Length;
            for (int i = 0; i < bytes.Length; i++) hash = hash * 31 + bytes[i];
            return hash;
        }

        // Distinct constants: Roslyn copies them from a <PrivateImplementationDetails> RVA field (cpblk).
        public static int Constants()
        {
            Span<byte> bytes = stackalloc byte[] { 1, 2, 3, 250, 7, 9, 0, 128 };
            return Fold(bytes);
        }

        // One repeated nonzero constant: Roslyn fills the block (initblk).
        public static int Repeated()
        {
            Span<byte> bytes = stackalloc byte[] { 5, 5, 5, 5, 5 };
            return Fold(bytes);
        }

        // Values known only at run time: one store per element.
        public static int Computed() => ComputedFrom(3, 40);

        private static int ComputedFrom(int a, int b)
        {
            Span<byte> bytes = stackalloc byte[] { (byte)a, (byte)b, (byte)(a + b), (byte)(a * b), 1 };
            return Fold(bytes);
        }

        // Wider elements.
        public static int Integers()
        {
            Span<int> values = stackalloc int[] { 1, -2, 300000, 7 };
            int hash = 0;
            for (int i = 0; i < values.Length; i++) hash = hash * 31 + values[i];
            return hash;
        }

        public static int Characters()
        {
            Span<char> text = stackalloc char[] { 'S', 'W', 'é', 'z' };
            return text.Length * 100000 + text[0] + text[1] * 2 + text[2] * 3 + text[3] * 4;
        }

        // The pointer form, without a Span.
        public static unsafe int Pointer()
        {
            byte* bytes = stackalloc byte[] { 9, 8, 7, 6, 5, 4 };
            return Fold(new ReadOnlySpan<byte>(bytes, 6));
        }
    }
}
