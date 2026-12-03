using System;
using System.Runtime.CompilerServices;

namespace RootObjectSlotsFixture
{
    // A class without overrides: Equals is reference equality, GetHashCode the identity hash.
    public sealed class Plain
    {
        public int Value;
    }

    // A value-like class that overrides all three root slots.
    public sealed class Point
    {
        public readonly int X, Y;
        public Point(int x, int y) { X = x; Y = y; }
        public override bool Equals(object obj) => obj is Point other && other.X == X && other.Y == Y;
        public override int GetHashCode() => X * 31 + Y;
        public override string ToString() => "(" + X + "," + Y + ")";
    }

    // Decisions 0162 and 0163. Identity hash values are unspecified on the CLR (and differ between
    // runs), so identity kernels return properties of them. StringHash* kernels return exact values:
    // the runner fixes the Marvin seed and the oracle computes CoreLib's Marvin with that seed.
    public static class Kernels
    {
        // Calls through Object-typed receivers reach the root Equals / GetHashCode / ToString slots.
        private static bool Same(object left, object right) => left.Equals(right);
        private static int Hash(object value) => value.GetHashCode();
        private static string Text(object value) => value.ToString();

        public static int IdentityHashIsStable()
        {
            var item = new Plain();
            int first = RuntimeHelpers.GetHashCode(item);
            return first != 0 && first == RuntimeHelpers.GetHashCode(item) && first == Hash(item) && first == item.GetHashCode() ? 1 : 0;
        }

        public static int NullIdentityHash() => RuntimeHelpers.GetHashCode(null);

        public static int IdentityHashFitsCoreClrRange()
        {
            int bad = 0;
            for (int i = 0; i < 32; i++)
            {
                int hash = RuntimeHelpers.GetHashCode(new Plain());
                if (hash <= 0 || hash >= 1 << 26) bad++;
            }
            return bad;
        }

        // Distinct objects get distinct identity hashes in a sample of 64 (pairwise check).
        public static int DistinctObjectsDistinctHashes()
        {
            var hashes = new int[64];
            for (int i = 0; i < hashes.Length; i++) hashes[i] = RuntimeHelpers.GetHashCode(new Plain());
            int collisions = 0;
            for (int i = 0; i < hashes.Length; i++)
                for (int j = i + 1; j < hashes.Length; j++)
                    if (hashes[i] == hashes[j]) collisions++;
            return collisions;
        }

        public static int ReferenceEqualsThroughRoot()
        {
            var a = new Plain { Value = 1 };
            var b = new Plain { Value = 1 };
            return (Same(a, a) ? 1 : 0) + (Same(a, b) ? 10 : 0) + (Same(a, null) ? 100 : 0);
        }

        public static int OverriddenEqualsThroughRoot()
        {
            object a = new Point(2, 3), b = new Point(2, 3), c = new Point(3, 2);
            return (Same(a, b) ? 1 : 0) + (Same(a, c) ? 10 : 0) + (Same(a, "x") ? 100 : 0);
        }

        public static int OverriddenHashThroughRoot() => Hash(new Point(4, 5));

        public static int StringEqualsThroughRoot()
        {
            object a = "abc", b = new string(new[] { 'a', 'b', 'c' });
            return (Same(a, b) ? 1 : 0) + (Hash(a) == Hash(b) ? 10 : 0) + (Same(a, "abd") ? 100 : 0);
        }

        public static int BoxedIntThroughRoot()
        {
            object a = 42, b = 42, c = 43;
            return (Same(a, b) ? 1 : 0) + (Same(a, c) ? 10 : 0) + Hash(a) * 100;
        }

        public static int ArrayThroughRoot()
        {
            object array = new int[3];
            return (Same(array, array) ? 1 : 0) + (Same(array, new int[3]) ? 10 : 0) +
                (Hash(array) == RuntimeHelpers.GetHashCode(array) ? 100 : 0);
        }

        // A Type value at the root Equals / GetHashCode slots (swarm G4, #453). RuntimeType's overrides are
        // reference equality and RuntimeHelpers.GetHashCode(this); the descriptor arm runs the root bodies.
        public static int TypeThroughRoot()
        {
            object type = typeof(Plain);
            return (Same(type, typeof(Plain)) ? 1 : 0) + (Same(type, typeof(Point)) ? 10 : 0) +
                (Hash(type) == RuntimeHelpers.GetHashCode(type) ? 100 : 0) + (Hash(type) == Hash(typeof(Plain)) ? 1000 : 0) +
                (Same(type, new Plain()) ? 10000 : 0);
        }

        public static int ToStringThroughRoot() => Text(new Point(7, 8)).Length * 10 + Text(new Plain()).Length;

        // Exact Marvin values (fixed seed): empty, one unit (odd tail), even and odd lengths,
        // non-ASCII code units, and a hash reached through an Object receiver.
        public static int StringHashEmpty() => "".GetHashCode();
        public static int StringHashOne() => "a".GetHashCode();
        public static int StringHashTwo() => "ab".GetHashCode();
        public static int StringHashThree() => "abc".GetHashCode();
        public static int StringHashLonger() => "System.Windows.Forms".GetHashCode();
        public static int StringHashNonAscii() => "été 中文".GetHashCode();
        public static int StringHashThroughRoot() => Hash("WinForms");
    }
}
