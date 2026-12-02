using System;

namespace ConstrainedScalars
{
    // `value.CompareTo(other)` and `value.Equals(object)` on a generic T compile to
    // `ldarga; constrained. !!T; callvirt`. CoreLib's argument guards use this with T = uint:
    // ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)index, (uint)length) in String.Insert.
    public static class Kernels
    {
        private static int Compare<T>(T a, T b) where T : IComparable<T> => a.CompareTo(b);

        private static bool Same<T>(T a, object b) => a.Equals(b);

        private static int Above<T>(T value, T limit) where T : IComparable<T> => value.CompareTo(limit) > 0 ? 1 : 0;

        public static int UnsignedCompare() =>
            Compare(3u, 0xFFFFFFF0u) * 100 + Compare(0xFFFFFFF0u, 3u) * 10 + Compare(7u, 7u); // -90

        // Unsigned ordering: a signed comparison would report 0x80000000u as below 1u.
        public static int UnsignedGuard() => Above(5u, 4u) * 10 + Above(0x80000000u, 1u); // 11

        public static int UnsignedEquals() =>
            (Same(12u, (object)12u) ? 10 : 0) + (Same(12u, (object)12) ? 1 : 0); // 10: boxed int is not a uint

        // Int32 (worked before): controls for the shared four-byte cell.
        public static int SignedCompare() => Compare(-3, 4) * 100 + Compare(9, 2) * 10 + Compare(5, 5); // -90

        public static int SignedEquals() =>
            (Same(12, (object)12) ? 10 : 0) + (Same(12, (object)12u) ? 1 : 0); // 10

        // Only the four-byte scalars share the Int32Location cell: a constrained Int64 call stays diagnosed.
        public static int RejectWideCompare() => Compare(3L, 4L);
    }
}
