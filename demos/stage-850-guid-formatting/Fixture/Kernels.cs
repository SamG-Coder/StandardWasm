using System;
using System.Text;

namespace GuidFormatting
{
    // Guid.ToString and TryFormat (#232: Guid.TryFormatCore, first JIT 179). TryFormatCore<TChar> writes the digits
    // through `fixed (TChar* dest = &MemoryMarshal.GetReference(destination))`, a pin of a writable span's reference.
    public static class Probe
    {
        private static readonly Guid Sample = new Guid(0x01234567, unchecked((short)0x89ab), unchecked((short)0xcdef),
            0x10, 0x32, 0x54, 0x76, 0x98, 0xba, 0xdc, 0xfe);

        // FNV-1a over the text, so a single wrong digit changes the value.
        private static int Hash(string text)
        {
            unchecked
            {
                int hash = (int)2166136261;
                foreach (char c in text) hash = (hash ^ c) * 16777619;
                return hash;
            }
        }

        private static int Hash(ReadOnlySpan<char> text)
        {
            unchecked
            {
                int hash = (int)2166136261;
                foreach (char c in text) hash = (hash ^ c) * 16777619;
                return hash;
            }
        }

        public static int Default() => Hash(Sample.ToString());

        public static int Formats() => Hash(Sample.ToString("N")) ^ Hash(Sample.ToString("D")) * 3;

        public static int Braces() => Hash(Sample.ToString("B")) ^ Hash(Sample.ToString("P")) * 5;

        public static int HexForm() => Hash(Sample.ToString("X"));

        // A stackalloc'd destination: a native view, pinned in place.
        public static int NativeSpan()
        {
            Span<char> buffer = stackalloc char[40];
            return Sample.TryFormat(buffer, out int written) ? Hash(buffer.Slice(0, written)) ^ written : -1;
        }

        // A destination one character too short: TryFormat writes nothing and returns false.
        public static int TooShort()
        {
            var buffer = new char[35];
            return (Sample.TryFormat(buffer, out int written) ? 1 : 0) * 100 + written;
        }

        // The UTF-8 form, TryFormatCore<byte>: a pin of a writable Span<byte>.
        public static int Utf8()
        {
            var bytes = new byte[38];
            if (!Sample.TryFormat(bytes, out int written, "B")) return -1;
            unchecked
            {
                int hash = (int)2166136261;
                for (int i = 0; i < written; i++) hash = (hash ^ bytes[i]) * 16777619;
                return hash ^ written;
            }
        }

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { Default(), Formats(), Braces(), HexForm(), NativeSpan(), TooShort(), Utf8() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
