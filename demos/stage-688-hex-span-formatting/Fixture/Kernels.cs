using System;

namespace HexSpanFormatting
{
    // Each kernel formats integers into a char span with a hex format ("X", "x8", ...), which Int32/Int64.TryFormat
    // send to CoreLib's Number.TryInt32ToHexStr<char> / TryInt64ToHexStr<char>. A digest folds the result, the count
    // written and every destination char, so a write past the digits or a partial write on failure shows up.
    public static class Kernels
    {
        private static int Digest(bool ok, int written, char[] buffer)
        {
            int digest = (ok ? 1 : 2) * 100 + written;
            foreach (char c in buffer) digest = unchecked(digest * 31 + c);
            return digest;
        }

        private static char[] Filled(int length)
        {
            var buffer = new char[length];
            for (int i = 0; i < length; i++) buffer[i] = '#';
            return buffer;
        }

        // Upper and lower case, padding beyond the digit count, and a negative value's two's-complement bits.
        public static int Int32Formats()
        {
            var a = Filled(10); bool ok1 = 0xBEEF.TryFormat(a, out int n1, "X");
            var b = Filled(10); bool ok2 = 0x2A.TryFormat(b, out int n2, "x8");
            var c = Filled(10); bool ok3 = (-2).TryFormat(c, out int n3, "X");
            var d = Filled(4); bool ok4 = 0.TryFormat(d, out int n4, "X2");
            return unchecked(Digest(ok1, n1, a) * 7 + Digest(ok2, n2, b) * 5 + Digest(ok3, n3, c) * 3 + Digest(ok4, n4, d));
        }

        // A precision shorter than the digits does not truncate; too small a destination fails and writes nothing.
        public static int ShortPrecisionAndShortDestination()
        {
            var a = Filled(10); bool ok1 = 0x12345.TryFormat(a, out int n1, "X2");
            var b = Filled(4); bool ok2 = 0x12345.TryFormat(b, out int n2, "X");
            return unchecked(Digest(ok1, n1, a) * 5 + Digest(ok2, n2, b));
        }

        public static int Int64Formats()
        {
            var a = Filled(20); bool ok1 = long.MinValue.TryFormat(a, out int n1, "X");
            var b = Filled(20); bool ok2 = 0x1234567890L.TryFormat(b, out int n2, "x16");
            var c = Filled(20); bool ok3 = (-1L).TryFormat(c, out int n3, "x");
            return unchecked(Digest(ok1, n1, a) * 7 + Digest(ok2, n2, b) * 3 + Digest(ok3, n3, c));
        }
    }
}
