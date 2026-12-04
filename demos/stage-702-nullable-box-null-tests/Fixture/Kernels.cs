using System;
using System.Runtime.CompilerServices;

namespace NullableBoxNullTests
{
    // A struct in the shape of System.Drawing.Color: a name, a packed value and two small fields.
    public struct Shade
    {
        public string Name;
        public long Value;
        public short Known, State;
    }

    public enum Corner { Default, DoNotRound, Round, RoundSmall }

    // The shape of WinForms' PropertyStore: values are kept as objects, and a value type is kept in a StrongBox<T>.
    public sealed class Store
    {
        private readonly object[] _values = new object[8];

        public void Set<T>(int key, T value) => _values[key] = new StrongBox<T>(value);

        // PropertyStore.TryGetValue<T>: `return value is not null`, which boxes T and compares the box with null
        // (`box !!0; ldnull; cgt.un`). For T = Shade? or Corner? the box is null exactly when the value is empty.
        public bool TryGetValue<T>(int key, out T value)
        {
            if (_values[key] is StrongBox<T> box)
            {
                value = box.Value;
                return value is not null;
            }
            value = default;
            return false;
        }
    }

    public static class Kernels
    {
        // `box !!0; ldnull; ceq`
        private static bool IsNull<T>(T value) => value is null;

        // `box !!0; brfalse`
        private static int CountSet<T>(T first, T second)
        {
            int count = 0;
            if (first != null) count++;
            if (second != null) count++;
            return count;
        }

        public static int StoredNullableStruct()
        {
            var store = new Store();
            store.Set<Shade?>(1, new Shade { Name = "Coral", Value = 0x7f50, Known = 3, State = 1 });
            store.Set<Shade?>(2, null);
            bool hasFirst = store.TryGetValue(1, out Shade? first);
            bool hasSecond = store.TryGetValue(2, out Shade? second);
            bool hasMissing = store.TryGetValue(3, out Shade? missing);
            return (hasFirst ? 1000 : 0) + (hasSecond ? 100 : 0) + (hasMissing ? 10 : 0) +
                (first.HasValue && first.Value.Name == "Coral" ? (int)first.Value.Value : 0) +
                (second.HasValue || missing.HasValue ? 1 : 0);
        }

        public static int StoredNullableEnum()
        {
            var store = new Store();
            store.Set<Corner?>(4, Corner.RoundSmall);
            store.Set<Corner?>(5, null);
            bool hasFirst = store.TryGetValue(4, out Corner? first);
            bool hasSecond = store.TryGetValue(5, out Corner? second);
            return (hasFirst ? 100 : 0) + (hasSecond ? 10 : 0) + (int)first.GetValueOrDefault() + (second.HasValue ? 1000 : 0);
        }

        public static int CompareWithNull()
        {
            int? some = 0, none = null;
            Shade? shade = new Shade(), empty = null;
            return (IsNull(some) ? 1 : 0) + (IsNull(none) ? 10 : 0) + (IsNull(shade) ? 100 : 0) + (IsNull(empty) ? 1000 : 0);
        }

        public static int BranchOnNull()
        {
            long? some = -1, none = null;
            Corner? corner = Corner.Default, empty = null;
            return CountSet(some, none) * 100 + CountSet(corner, corner) * 10 + CountSet(empty, empty);
        }

        // The nullable-typed field read before the box keeps its own NullReferenceException.
        private sealed class Holder { public int? Value = 7; }

        public static int ReadBeforeTest()
        {
            Holder holder = null;
            try { return IsNull(holder.Value) ? 1 : 2; }
            catch (NullReferenceException) { return 3; }
        }
    }
}
