using System;

namespace ByteCompare
{
    // MemoryExtensions.SequenceCompareTo over byte spans (#232: SpanHelpers.SequenceCompareTo(ref byte, ...) @610 calls
    // Byte.CompareTo on `Unsafe.AddByteOffset(ref first, i)`, a byte receiver through a managed location; Stage 698).
    public static class Probe
    {
        private static readonly byte[] Abc = { 1, 2, 3 };

        private static int Compare(byte[] left, byte[] right) =>
            Math.Sign(new Span<byte>(left).SequenceCompareTo(new ReadOnlySpan<byte>(right)));

        public static int Equal() => Compare(Abc, new byte[] { 1, 2, 3 });
        public static int FirstDiffers() => Compare(Abc, new byte[] { 9, 2, 3 }) * 10 + Compare(new byte[] { 200 }, new byte[] { 7 });
        public static int LastDiffers() => Compare(Abc, new byte[] { 1, 2, 4 });
        public static int ShorterPrefix() => Compare(new byte[] { 1, 2 }, Abc);
        public static int LongerPrefix() => Compare(Abc, new byte[] { 1, 2 });
        public static int Empty() => Compare(new byte[0], new byte[0]) * 10 + Compare(new byte[0], Abc);

        // Longer than one vector, differing near the end.
        public static int Long()
        {
            var left = new byte[70];
            var right = new byte[70];
            for (int i = 0; i < left.Length; i++) left[i] = right[i] = (byte)(i * 7);
            right[66] = 255;
            return Compare(left, right) * 10 + Compare(right, left);
        }

        // The same receiver shape in an ordinary library: Byte's instance methods called on an array element's address
        // and on a local's.
        public static int ByteReceiver()
        {
            var bytes = new byte[] { 5, 9, 200 };
            byte local = 9;
            return bytes[0].CompareTo(bytes[1]) * 1000 + bytes[2].CompareTo(local) * 100 +
                (bytes[1].Equals(local) ? 10 : 0) + bytes[2].GetHashCode() % 7;
        }

        // Runs in Edge today: the byte receivers. The span comparisons are in the oracle but not in All: generic
        // MemoryExtensions.SequenceCompareTo<byte> reaches MemoryMarshal.GetReference<byte>, whose `ref byte` result
        // has no writable form for a byte span yet (Stage 659 keeps byte span references read-only).
        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { ByteReceiver() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
