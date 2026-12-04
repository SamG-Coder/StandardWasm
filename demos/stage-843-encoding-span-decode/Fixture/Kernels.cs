using System;
using System.Text;

namespace SpanDecode
{
    // Encoding.GetString(ReadOnlySpan<byte>) (#232: BinaryReader.ReadString and ResourceReader decode resource strings with
    // it, Stage 840's stop). Its body pins the span (GetNonNullPinnableReference) and passes the pointer to
    // String.CreateStringFromEncoding, which decodes into a fresh string through Encoding.GetChars. Each kernel hashes the
    // decoded text and compares with the x86 CLR. Latin1 and UTF-16 decode in managed code; ASCII widens through
    // Ascii.WidenAsciiToUtf16 (a Vector128 path) and UTF-8 validates through Utf8Utility.GetPointerToFirstInvalidByte,
    // separate stops.
    public static class Kernels
    {
        private static readonly byte[] s_ascii = { 0x7a, 0x48, 0x65, 0x6c, 0x6c, 0x6f, 0x2c, 0x20, 0x57, 0x61, 0x73, 0x6d, 0x21, 0x7a };
        private static readonly byte[] s_latin1 = { 0x41, 0xe9, 0xe8, 0xff, 0x20, 0xa9 };
        private static readonly byte[] s_unicode = { 0x00, 0x48, 0x00, 0xe9, 0x00, 0xa9, 0x03, 0x21, 0x00 };

        private static int Hash(string text)
        {
            int hash = text.Length;
            foreach (char c in text) hash = unchecked(hash * 31 + c);
            return hash;
        }

        public static int Latin1Slice() => Hash(Encoding.Latin1.GetString(new ReadOnlySpan<byte>(s_ascii, 1, 12)));

        public static int Latin1Whole() => Hash(Encoding.Latin1.GetString(new ReadOnlySpan<byte>(s_latin1)));

        public static int UnicodeOddOffset() => Hash(Encoding.Unicode.GetString(new ReadOnlySpan<byte>(s_unicode, 1, 6)));

        // Empty views decode to string.Empty itself, as CreateStringFromEncoding returns it.
        public static int EmptySpan() => Encoding.Unicode.GetString(new ReadOnlySpan<byte>(s_ascii, 3, 0)).Length + 10 +
            (ReferenceEquals(Encoding.Latin1.GetString(new ReadOnlySpan<byte>(new byte[0])), string.Empty) ? 100 : 0);

        public static int StackallocBuffer()
        {
            Span<byte> buffer = stackalloc byte[4];
            buffer[0] = 0x57; buffer[1] = 0x61; buffer[2] = 0x73; buffer[3] = 0x6d;
            return Hash(Encoding.Latin1.GetString(buffer));
        }
    }
}
