using System;

namespace Int64Receiver
{
    // Mirrors CoreLib's EraInfo: a class with a long field whose address is the receiver of
    // Int64.CompareTo (JapaneseCalendar.CompareEraRanges: ldflda EraInfo::ticks; call Int64::CompareTo).
    public sealed class Era
    {
        public long Ticks;

        public Era(long ticks) => Ticks = ticks;
    }

    public sealed class Counter
    {
        public ulong Value;

        public Counter(ulong value) => Value = value;
    }

    public static class Probe
    {
        private static int CompareEraRanges(Era a, Era b) => b.Ticks.CompareTo(a.Ticks);

        public static int ClassFieldReceiver()
        {
            var older = new Era(-621355968000000000L);
            var newer = new Era(636905088000000000L);
            return CompareEraRanges(older, newer) > 0 && CompareEraRanges(newer, older) < 0 &&
                CompareEraRanges(newer, new Era(newer.Ticks)) == 0 ? 1301 : 0;
        }

        private static int Compare(long left, long right) => left.CompareTo(right);

        private static int CompareUnsigned(ulong left, ulong right) => left.CompareTo(right);

        // Signed and unsigned order differ at the sign bit; an i32 or signedness slip shows here.
        public static int SignedAndUnsignedExtremes()
        {
            return Compare(long.MinValue, long.MaxValue) < 0 && Compare(long.MaxValue, long.MinValue) > 0 &&
                Compare(0x100000000L, 1L) > 0 && Compare(-1L, -1L) == 0 &&
                CompareUnsigned(ulong.MaxValue, 1UL) > 0 && CompareUnsigned(0x8000000000000000UL, 0x7fffffffffffffffUL) > 0 &&
                CompareUnsigned(0UL, 0UL) == 0 ? 1303 : 0;
        }

        public static int DifferentInstanceMethods()
        {
            long value = -0x123456789L;
            ulong unsigned = 0xfedcba9876543210UL;
            return value.Equals(-0x123456789L) && !value.Equals(0x123456789L) &&
                value.GetHashCode() == ((int)value ^ (int)(value >> 32)) &&
                unsigned.Equals(0xfedcba9876543210UL) && unsigned.GetHashCode() == ((int)unsigned ^ (int)(unsigned >> 32))
                ? 1307 : 0;
        }

        private static int ChangeAndCompare(ref ulong alias, Counter receiver)
        {
            receiver.Value = 5;
            return alias.CompareTo(7UL);
        }

        // The receiver is a live location: a write through the owning object before the call is observed.
        public static int LiveClassField()
        {
            var receiver = new Counter(ulong.MaxValue);
            return ChangeAndCompare(ref receiver.Value, receiver) < 0 && receiver.Value == 5 ? 1319 : 0;
        }

        private static int CompareElement(ref long element, long other) => element.CompareTo(other);

        public static int ArrayElement()
        {
            var values = new[] { 0x7000000000000000L, -29L };
            return CompareElement(ref values[0], 41) > 0 &&
                CompareElement(ref values[1], -29) == 0 && values[0] == 0x7000000000000000L ? 1321 : 0;
        }

        public static int BoxedAndDirect()
        {
            long value = 0x500000000L;
            object boxed = value;
            value = -61;
            return (long)boxed == 0x500000000L && value.CompareTo(-53L) < 0 ? 1327 : 0;
        }
    }
}
