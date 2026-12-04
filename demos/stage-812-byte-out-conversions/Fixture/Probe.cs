namespace ByteOut
{
    // Generic-math conversions into a byte, which write through `out byte` and `out T` (T = byte) parameters
    // (#232: Byte.CreateTruncating<T> @0x2a passes `ldloca` of a byte local; TryConvertFromTruncating writes it through a
    // conditional expression, and Int32.TryConvertToTruncating<byte> with stobj/initobj !!0; Stage 812).
    public static class Probe
    {
        public static int FromIntegers() =>
            byte.CreateTruncating(300) + byte.CreateTruncating(-1L) * 1000 + byte.CreateTruncating(0x1_0000_0107UL) * 1000000;

        public static int FromChar() => byte.CreateTruncating((char)0x1ff) + byte.CreateTruncating((short)-3) * 1000;

        // The same shapes in an ordinary library: a conditional expression and `default` through `out byte`, and a
        // generic `out T` written with stobj and initobj for T = byte, given a local and an array element.
        private static bool Clamp(int value, out byte result)
        {
            if (value < 0) { result = default; return false; }
            result = value > 255 ? (byte)255 : (byte)value;
            return true;
        }

        private static bool Pick<T>(bool use, T value, out T result)
        {
            if (!use) { result = default; return false; }
            result = value;
            return true;
        }

        public static int LibraryOut()
        {
            var bytes = new byte[2];
            bool a = Clamp(300, out byte high), b = Clamp(-4, out byte low), c = Clamp(17, out bytes[1]);
            return high + low * 1000 + bytes[1] * 100000 + (a ? 1 : 0) + (b ? 2 : 0) + (c ? 4 : 0);
        }

        public static int LibraryGeneric()
        {
            byte kept = 9;
            bool a = Pick(true, (byte)200, out kept);
            bool b = Pick(false, (byte)7, out byte cleared);
            return kept + cleared * 1000 + (a ? 10000 : 0) + (b ? 100000 : 0);
        }

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { FromIntegers(), FromChar(), LibraryOut(), LibraryGeneric() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
