using System.Numerics;

namespace SixteenBitOut
{
    // Generic-math conversions into 16-bit types write through `out char`/`out short` (T = char or short), including the
    // fallback `result = default` of UInt32.TryConvertToTruncating<T> (#232, @0x1cd; Stage 872).
    public static class Probe
    {
        private static T Convert<T, TFrom>(TFrom value) where T : INumberBase<T> where TFrom : INumberBase<TFrom> =>
            T.CreateTruncating(value);

        public static int FromUInt() =>
            Convert<char, uint>(70000u) + Convert<short, uint>(70000u) * 3 + Convert<char, uint>(65u) * 100000;

        public static int FromSigned() =>
            Convert<short, int>(-70000) + Convert<char, long>(-1L) * 10 + Convert<short, long>(0x1_2345_6789L) * 7;

        // The same in an ordinary library: a generic `out T` written with stobj and cleared with initobj for T = char and
        // T = short, given locals.
        private static bool Pick<T>(bool use, T value, out T result)
        {
            if (!use) { result = default; return false; }
            result = value;
            return true;
        }

        public static int LibraryGeneric()
        {
            char kept = 'q';
            bool a = Pick(true, 'Z', out kept);
            bool b = Pick(false, 'y', out char cleared);
            bool c = Pick(false, (short)-9, out short zero);
            bool d = Pick(true, (short)-9, out short negative);
            return kept + cleared * 1000 + zero * 7 + negative * 100000 + (a ? 1 : 0) + (b ? 2 : 0) + (c ? 4 : 0) + (d ? 8 : 0);
        }

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { FromUInt(), FromSigned(), LibraryGeneric() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
