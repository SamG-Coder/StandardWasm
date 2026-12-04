using System.Text;

namespace Utf8Encoding
{
    // Encoding.UTF8 on the WinForms startup path (#232 first JIT 415, 420, 561, 563): UTF8Encoding.GetByteCount and
    // GetBytes pin the string and hand the pointer to CoreLib's transcoder; Encoding.GetString builds the string with
    // String.CreateStringFromEncoding (Stage 678).
    public static class Probe
    {
        // Built from char arrays so the literals stay ASCII in source.
        private static readonly string Mixed = new string(new[] { 'h', (char)0x00e9, (char)0x20ac, (char)0xd83d, (char)0xde00, '!' });
        private static readonly string LoneSurrogate = new string(new[] { 'a', (char)0xd800, 'b' });

        private static int Hash(byte[] bytes)
        {
            int hash = bytes.Length;
            foreach (byte b in bytes) hash = unchecked(hash * 31 + b);
            return hash;
        }

        private static int Hash(string text)
        {
            int hash = text.Length;
            foreach (char c in text) hash = unchecked(hash * 31 + c);
            return hash;
        }

        public static int CountAscii() => Encoding.UTF8.GetByteCount("hello, world");
        // 1 + 2 + 3 + 4 + 1 bytes.
        public static int CountMixed() => Encoding.UTF8.GetByteCount(Mixed);
        // A lone surrogate becomes U+FFFD, three bytes.
        public static int CountLoneSurrogate() => Encoding.UTF8.GetByteCount(LoneSurrogate);
        public static int BytesMixed() => Hash(Encoding.UTF8.GetBytes(Mixed));
        public static int BytesLoneSurrogate() => Hash(Encoding.UTF8.GetBytes(LoneSurrogate));
        public static int DecodeMixed() => Hash(Encoding.UTF8.GetString(new byte[] { 0x68, 0xc3, 0xa9, 0xe2, 0x82, 0xac, 0xf0, 0x9f, 0x98, 0x80 }));
        // An invalid byte decodes to U+FFFD.
        public static int DecodeInvalid() => Hash(Encoding.UTF8.GetString(new byte[] { 0x61, 0xff, 0x62 }));

        // The cases that run in Edge today: UTF8Encoding.GetByteCount(string), whose pinned string now reaches CoreLib's
        // transcoder (an allowlisted read-only input) and whose pointer reads are plain loads. The others are in the
        // oracle but not in All, each reaching a located trap:
        //   BytesMixed: GetBytesForSmallInput's Span<byte>(void*, int).ToArray over its stackalloc buffer (span work, G1);
        //   DecodeMixed: GetStringForSmallInput's `fixed (byte* p = bytes)` into GetCharsCommon, whose virtual
        //     fallback calls fail decision 0105's array-pin proof;
        //   CountLoneSurrogate, BytesLoneSurrogate, DecodeInvalid: Encoding's fallback paths.
        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { CountAscii(), CountMixed() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
