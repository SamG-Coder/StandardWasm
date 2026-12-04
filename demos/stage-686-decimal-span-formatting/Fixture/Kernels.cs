using System;

namespace DecimalSpanFormatting
{
    // Each kernel formats non-negative integers into a char span with the default format, as StringBuilder.Append(int)
    // and string interpolation do. Int32/UInt32/Int64/UInt64.TryFormat reach CoreLib's Number.TryUInt32ToDecStr<char>
    // or TryUInt64ToDecStr<char>. A digest folds the result, the count written and every destination char, so a
    // write past the digits or a partial write on failure shows up.
    public static class Kernels
    {
        private static int Digest(bool ok, int written, char[] buffer)
        {
            int digest = (ok ? 1 : 2) * 100 + written;
            foreach (char c in buffer) digest = unchecked(digest * 31 + c);
            return digest;
        }

        // uint and ulong format through a generic T, as StringBuilder.AppendSpanFormattable<T> does (Stage 673): a direct
        // `call UInt32::TryFormat` on the value's address needs a UInt32 receiver cell, which is lane G1b's.
        private static bool Format<T>(T value, Span<char> destination, out int written) where T : ISpanFormattable =>
            value.TryFormat(destination, out written, default, null);

        private static char[] Filled(int length)
        {
            var buffer = new char[length];
            for (int i = 0; i < length; i++) buffer[i] = '#';
            return buffer;
        }

        public static int Int32Values()
        {
            var a = Filled(12); bool ok1 = 7.TryFormat(a, out int n1);
            var b = Filled(12); bool ok2 = int.MaxValue.TryFormat(b, out int n2);
            var c = Filled(4); bool ok3 = 0.TryFormat(c, out int n3);
            return unchecked(Digest(ok1, n1, a) * 7 + Digest(ok2, n2, b) * 3 + Digest(ok3, n3, c));
        }

        // An exact fit succeeds; one char short fails, writes nothing to the destination and reports 0.
        public static int ExactAndShort()
        {
            var exact = Filled(5); bool ok1 = 12345.TryFormat(exact, out int n1);
            var shortBuffer = Filled(4); bool ok2 = 12345.TryFormat(shortBuffer, out int n2);
            return unchecked(Digest(ok1, n1, exact) * 5 + Digest(ok2, n2, shortBuffer));
        }

        public static int UInt32Values()
        {
            var a = Filled(12); bool ok1 = Format(uint.MaxValue, a, out int n1);
            var b = Filled(12); bool ok2 = Format(4000000000u, b, out int n2);
            return unchecked(Digest(ok1, n1, a) * 7 + Digest(ok2, n2, b));
        }

        public static int Int64Values()
        {
            var a = Filled(24); bool ok1 = long.MaxValue.TryFormat(a, out int n1);
            var b = Filled(24); bool ok2 = 9000000000L.TryFormat(b, out int n2);
            var c = Filled(10); bool ok3 = 12345678901L.TryFormat(c, out int n3);
            return unchecked(Digest(ok1, n1, a) * 7 + Digest(ok2, n2, b) * 3 + Digest(ok3, n3, c));
        }

        public static int UInt64Values()
        {
            var a = Filled(24); bool ok1 = Format(ulong.MaxValue, a, out int n1);
            var b = Filled(2); bool ok2 = Format(10UL, b, out int n2);
            return unchecked(Digest(ok1, n1, a) * 7 + Digest(ok2, n2, b));
        }
    }
}
