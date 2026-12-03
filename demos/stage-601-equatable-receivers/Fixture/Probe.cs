using System;

namespace EquatableReceivers
{
    // Stage 601 (#329, swarm G1): `constrained. T callvirt IEquatable<T>::Equals` on `ldarga` of a T
    // argument, the body of CoreLib's GenericEqualityComparer<T>.Equals (and IComparable<T>::CompareTo).
    // - A value T binds to T's own method on the argument's address: a struct's Equals, and now also
    //   int's and uint's Equals(T), as CompareTo(T) already did (Dictionary<int, V> compares keys this way).
    // - With T = string the receiver is a string and the call is an interface call on it. That is valid IL,
    //   but StandardWasm has no interface dispatch on System.String, so it is a located unsupported -2 at
    //   the constrained call, not a malformed -1 (which would also abort a decision 0180 trapping build).
    public static class Probe
    {
        private static bool Same<T>(T x, T y) where T : IEquatable<T> =>
            x != null ? y != null && x.Equals(y) : y == null;

        private static int Order<T>(T x, T y) where T : IComparable<T> => Math.Sign(x.CompareTo(y));

        public readonly struct Pair : IEquatable<Pair>
        {
            public readonly int Left, Right;
            public Pair(int left, int right) { Left = left; Right = right; }
            public bool Equals(Pair other) => Left == other.Left && Right == other.Right;
        }

        public static int IntSame() => (Same(7, 7) ? 1 : 0) + (Same(7, -7) ? 2 : 0) + (Same(int.MinValue, int.MinValue) ? 4 : 0);

        public static int UIntSame() => (Same(7u, 7u) ? 1 : 0) + (Same(uint.MaxValue, 0u) ? 2 : 0);

        public static int IntOrder() => Order(1, 2) * 10 + Order(uint.MaxValue, 1u);

        public static int PairSame() => (Same(new Pair(1, 2), new Pair(1, 2)) ? 1 : 0) + (Same(new Pair(1, 2), new Pair(2, 1)) ? 2 : 0);

        // The direct, non-generic string call compiles.
        public static int StringDirect() => ("ab".Equals("a" + "b") ? 1 : 0) + ("ab".Equals("ac") ? 2 : 0);

        // T = string: unsupported at Same's and Order's constrained calls.
        public static int StringSame() => Same("ab", "a" + "b") ? 1 : 0;

        public static int StringOrder() => Order("ab", "ac");
    }
}
