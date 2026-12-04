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

        // Lane C3b (#232, the current culture's IcuLocaleData.SearchCultureName): a stackalloc'd span, a native view whose
        // GetReference is a read-only byte location with no owner, compared with an array's span.
        public static int NativeSpan()
        {
            Span<byte> native = stackalloc byte[4];
            native[0] = 1; native[1] = 2; native[2] = 3; native[3] = 4;
            return Math.Sign(native.SequenceCompareTo(new ReadOnlySpan<byte>(new byte[] { 1, 2, 3, 5 }))) * 10 +
                Math.Sign(((ReadOnlySpan<byte>)native).SequenceCompareTo(new ReadOnlySpan<byte>(Abc)));
        }

        // SequenceEqual: a span against itself (Unsafe.AreSame), equal and unequal spans long enough for the
        // native-word loop (SpanHelpers.LoadNUInt reads Unsafe.ReadUnaligned<nuint>), and a native span.
        public static int Equality()
        {
            var left = new byte[19];
            var right = new byte[19];
            for (int i = 0; i < left.Length; i++) left[i] = right[i] = (byte)(i * 13);
            ReadOnlySpan<byte> span = left;
            int result = (span.SequenceEqual(span) ? 1000 : 0) + (span.SequenceEqual(right) ? 100 : 0);
            right[17] = 1;
            result += span.SequenceEqual(right) ? 10 : 0;
            Span<byte> native = stackalloc byte[19];
            for (int i = 0; i < native.Length; i++) native[i] = left[i];
            return result + (span.SequenceEqual(native) ? 1 : 0);
        }

        // Runs in Edge: the byte receivers and every span comparison. Lane C3b enabled the comparisons: GetReference<byte>'s
        // writable byte location narrows to `ref byte`'s read-only StaticByteLocation, Byte's receiver is that read-only
        // location, and Unsafe.AreSame and ReadUnaligned<nuint> are lowered.
        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { ByteReceiver(), Equal(), FirstDiffers(), LastDiffers(), ShorterPrefix(), LongerPrefix(),
                Empty(), Long(), NativeSpan(), Equality() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
