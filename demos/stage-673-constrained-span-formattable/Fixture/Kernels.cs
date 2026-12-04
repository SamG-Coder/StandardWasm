using System;

namespace ConstrainedSpanFormattable
{
    // Compiled strictly: every kernel builds and must return the x86 CLR's value. Each one reaches
    // `constrained. T callvirt ISpanFormattable::TryFormat` with a primitive T, the shape of CoreLib's
    // StringBuilder.AppendSpanFormattable<T> (which StringBuilder.Append(int) calls) and
    // DefaultInterpolatedStringHandler.AppendFormatted<T>. CoreLib's own TryFormat runs on the receiver cell.
    public static class Kernels
    {
        // AppendSpanFormattable's call: TryFormat(destination, out written, default format, null provider).
        private static int Format<T>(T value, char[] buffer) where T : ISpanFormattable
        {
            if (!value.TryFormat(buffer, out int written, default, null)) return -1;
            int digest = written;
            for (int i = 0; i < written; i++) digest = digest * 31 + buffer[i];
            return digest;
        }

        public static int Int32Value() => Format(12345, new char[16]);
        public static int UInt32Value() => Format(4000000000u, new char[16]);
        public static int Int64Value() => Format(9000000000L, new char[24]);

        // Too small a destination: TryFormat returns false, as on the CLR.
        public static int TooSmall() => Format(123456, new char[3]);
    }
}
