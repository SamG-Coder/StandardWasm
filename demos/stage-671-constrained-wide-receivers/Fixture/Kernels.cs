using System;
using System.Collections.Generic;

namespace ConstrainedWideReceivers
{
    // Compiled strictly: every kernel builds and must return the x86 CLR's value. Each one reaches
    // `constrained. T callvirt M` with T = long or ulong, which passes the receiver address as Stage 650's
    // Int64Location cell to CoreLib's own Int64/UInt64 override, without boxing (ECMA-335 III.2.1).
    public static class Kernels
    {
        private static int HashOf<T>(T value) => value.GetHashCode();
        private static bool EqualsObject<T>(T value, object other) => value.Equals(other);
        private static int Compare<T>(T left, T right) where T : IComparable<T> => left.CompareTo(right);
        private static bool Equate<T>(T left, T right) where T : IEquatable<T> => left.Equals(right);

        // Object::GetHashCode: Int64 and UInt64 fold the high word into the low one.
        public static int Hash() => HashOf((5L << 33) | 7) * 1000 + HashOf(-2L) * 10 + HashOf(ulong.MaxValue - 3);

        // Object::Equals(object): the same value boxed as long matches; an int box with the same value does not.
        public static int EqualsBoxed() =>
            (EqualsObject(7L, 7L) ? 1000 : 0) + (EqualsObject(7L, 7) ? 100 : 0) +
            (EqualsObject(9UL, (object)9UL) ? 10 : 0) + (EqualsObject(9UL, null) ? 1 : 0);

        // IComparable<T>.CompareTo, as CoreLib's ThrowIfGreaterThan<long> and GenericComparer<long>.Compare call it.
        public static int CompareTo() =>
            Compare(1L << 40, 3L) * 1000 + Compare(1UL, ulong.MaxValue) * 100 + Compare(-1L, -1L) * 10 + Compare(long.MinValue, 0L);

        // IEquatable<T>.Equals, as GenericEqualityComparer<long>.Equals calls it.
        public static int Equatable() => (Equate(1L << 40, 1L << 40) ? 10 : 0) + (Equate(2UL, 3UL) ? 1 : 0);

        // CoreLib's own comparers over long: GenericEqualityComparer<long>.Equals (IL_0013) and GetHashCode.
        public static int DefaultComparer() =>
            (EqualityComparer<long>.Default.Equals(3L << 35, 3L << 35) ? 1 : 0) * 100000 +
            EqualityComparer<long>.Default.GetHashCode((3L << 35) + 11);
    }
}
