using System;
using System.Buffers;

namespace FixedBuffers
{
    // A fixed buffer in a struct indexed through `this`, as CoreLib's BitVector256 (`fixed uint _values[8]`, the bitmap of
    // SearchValues over Latin-1 characters) does in Set and Contains (#232, BitVector256.Set @0x1c; Stage 813).
    public unsafe struct Bits
    {
        private fixed uint _values[8];

        public void Set(int c)
        {
            uint offset = (uint)(c >> 5);
            uint significantBit = 1u << c;
            _values[offset] |= significantBit;
        }

        public readonly bool Contains(int c) => (_values[c >> 5] & (1u << c)) != 0;

        public readonly uint Word(int index) => _values[index];
    }

    public sealed class Holder
    {
        public Bits Bits;
    }

    public static class Probe
    {
        private static int Count(in Bits bits)
        {
            int count = 0;
            for (int c = 0; c < 256; c++) if (bits.Contains(c)) count += c;
            return count;
        }

        public static int ClassField()
        {
            var holder = new Holder();
            foreach (int c in new[] { 0, 31, 32, 65, 200, 255 }) holder.Bits.Set(c);
            return Count(holder.Bits) * 10 + (holder.Bits.Contains(64) ? 1 : 0);
        }

        public static int Local()
        {
            var bits = new Bits();
            bits.Set(7);
            bits.Set(100);
            var copy = bits;
            bits.Set(101);
            return Count(bits) * 1000 + Count(copy);
        }

        public static int HighBits()
        {
            var holder = new Holder();
            holder.Bits.Set(255);
            holder.Bits.Set(224);
            return (int)(holder.Bits.Word(7) >> 16) + (int)holder.Bits.Word(0);
        }

        // CoreLib's own BitVector256, built by SearchValues.Create over Latin-1 characters.
        public static int Latin1Search()
        {
            var values = SearchValues.Create("xyz~" + (char)0xe9 + (char)0xfc);
            string text = "hello w" + (char)0xfc + "rld";
            return text.AsSpan().IndexOfAny(values) * 100 + "abc".AsSpan().IndexOfAny(values) + (values.Contains((char)0xe9) ? 7 : 0);
        }

        // Runs in Edge today: the library fixed buffers. Latin1Search is in the oracle but not in All: this character set
        // makes SearchValues choose BitmapCharSearchValues, whose IndexOfAny passes a read-only span reference to a generic
        // IndexOfAny(ref char, int) that copies it into ref locals (Unsafe.ByteOffset, AreSame), a separate gap.
        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { ClassField(), Local(), HighBits() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
