using System;

namespace BooleanAndFloatReceivers
{
    // The shape of WinForms' PropertyStore.AddOrRemoveValue<T>: a value equal to the default is removed, which C#
    // compiles to `ldarga value; ldarg defaultValue; box !!0; constrained. !!0 callvirt Object::Equals`.
    public sealed class Store
    {
        private readonly object[] _values = new object[4];

        public bool AddOrRemoveValue<T>(int key, T value, T defaultValue = default)
        {
            bool isDefault = value is null ? defaultValue is null : value.Equals(defaultValue);
            _values[key] = isDefault ? null : (object)value;
            return !isDefault;
        }

        public int Count()
        {
            int count = 0;
            foreach (object value in _values) if (value != null) count++;
            return count;
        }
    }

    public static class Kernels
    {
        private static int Hash<T>(T value) => value.GetHashCode();
        private static string Text<T>(T value) => value.ToString();
        private static int Compare<T>(T left, T right) where T : IComparable<T> => left.CompareTo(right);

        public static int StoreBooleans()
        {
            var store = new Store();
            return (store.AddOrRemoveValue(0, true) ? 10 : 0) + (store.AddOrRemoveValue(1, false) ? 100 : 0) +
                (store.AddOrRemoveValue(2, true, true) ? 1000 : 0) + store.Count();
        }

        public static int StoreDoubles()
        {
            var store = new Store();
            return (store.AddOrRemoveValue(0, 1.0) ? 10 : 0) + (store.AddOrRemoveValue(1, 0.0) ? 100 : 0) +
                (store.AddOrRemoveValue(2, -0.0) ? 1000 : 0) + (store.AddOrRemoveValue(3, double.NaN, double.NaN) ? 10000 : 0) +
                store.Count();
        }

        public static int StoreSingles()
        {
            var store = new Store();
            return (store.AddOrRemoveValue(0, 0.5f) ? 10 : 0) + (store.AddOrRemoveValue(1, 0.5f, 0.5f) ? 100 : 0) + store.Count();
        }

        // Direct calls: `ldloca; ...; call Boolean::Equals(object)` and the like.
        public static int DirectEquals()
        {
            bool yes = true;
            double half = 0.5, nan = double.NaN;
            float one = 1f;
            object boxedYes = true, boxedHalf = 0.5, boxedOneSingle = 1f, boxedOneDouble = 1.0;
            return (yes.Equals(boxedYes) ? 1 : 0) + (half.Equals(boxedHalf) ? 10 : 0) + (nan.Equals((object)double.NaN) ? 100 : 0) +
                (one.Equals(boxedOneSingle) ? 1000 : 0) + (one.Equals(boxedOneDouble) ? 10000 : 0) + (yes.Equals(boxedHalf) ? 100000 : 0);
        }

        public static int Hashes() =>
            Hash(true) + Hash(false) * 10 + (Hash(2.0) == 2.0.GetHashCode() ? 100 : 0) + (Hash(-0.0) == Hash(0.0) ? 1000 : 0) +
            (Hash(1.5f) == 1.5f.GetHashCode() ? 10000 : 0);

        public static int RawHashes() => Hash(2.0) ^ Hash(0.25f);

        public static int Comparisons() =>
            Compare(false, true) + 10 * Compare(true, false) + 100 * Compare(2.5, 2.5) + 1000 * Compare(1f, 3f);

        public static int BooleanText() => Text(true).Length * 10 + Text(false).Length;
    }
}
