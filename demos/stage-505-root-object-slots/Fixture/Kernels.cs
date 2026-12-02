using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RootObjectSlotsFixture
{
    // A class without overrides: Equals is reference equality, GetHashCode the identity hash.
    public sealed class Plain
    {
        public int Value;
    }

    // A value-like class that overrides both root slots.
    public sealed class Point
    {
        public readonly int X, Y;
        public Point(int x, int y) { X = x; Y = y; }
        public override bool Equals(object obj) => obj is Point other && other.X == X && other.Y == Y;
        public override int GetHashCode() => X * 31 + Y;
        public override string ToString() => "(" + X + "," + Y + ")";
    }

    // Decisions 0162 and 0163. Identity hash values are unspecified on the CLR (and differ between
    // runs), so every kernel returns a property of them, never a raw value.
    public static class Kernels
    {
        // Calls through Object-typed receivers reach the root Equals / GetHashCode slots.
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

        public static int DistinctObjectsDistinctHashes()
        {
            var seen = new HashSet<int>();
            for (int i = 0; i < 64; i++) seen.Add(RuntimeHelpers.GetHashCode(new Plain()));
            return seen.Count;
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

        public static int StringThroughRoot()
        {
            object a = "abc", b = new string(new[] { 'a', 'b', 'c' });
            // String.GetHashCode is randomized per process: compare, do not report it.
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

        public static int ToStringThroughRoot() => Text(new Point(7, 8)).Length * 10 + Text(new Plain()).Length;

        public static int DictionaryKeyedByIdentity()
        {
            var keys = new Plain[20];
            var map = new Dictionary<object, int>();
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = new Plain { Value = i };
                map[keys[i]] = i * i;
            }
            int sum = 0;
            foreach (Plain key in keys) sum += map[key];
            return sum * 10 + (map.ContainsKey(new Plain()) ? 1 : 0);
        }

        public static int HashSetMixesIdentityAndValues()
        {
            var set = new HashSet<object> { new Point(1, 1), new Point(1, 1), new Plain(), new Plain(), "s", "s", 7, 7 };
            return set.Count;
        }
    }
}
