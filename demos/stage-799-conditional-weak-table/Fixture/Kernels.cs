using System;
using System.Runtime.CompilerServices;

namespace ConditionalWeakTables
{
    public sealed class Key { public int Id; public Key(int id) { Id = id; } }
    public sealed class Value { public int Data; public Value() { } public Value(int data) { Data = data; } }

    // ConditionalWeakTable<TKey, TValue>, as SharedArrayPool<T> keeps its per-thread buckets and WinForms its per-object
    // state. Lookups go through RuntimeHelpers.TryGetHashCode: a key whose identity hash was never assigned is absent.
    public static class Kernels
    {
        public static int AddAndFind()
        {
            var table = new ConditionalWeakTable<Key, Value>();
            Key a = new Key(1), b = new Key(2), stranger = new Key(3);
            table.Add(a, new Value(10));
            table.Add(b, new Value(20));
            int found = table.TryGetValue(a, out Value va) ? va.Data : -1;
            int other = table.TryGetValue(b, out Value vb) ? vb.Data : -1;
            int missing = table.TryGetValue(stranger, out _) ? 1 : 0;
            return found * 1000 + other * 10 + missing;
        }

        public static int RemoveAndReplace()
        {
            var table = new ConditionalWeakTable<Key, Value>();
            var key = new Key(4);
            table.Add(key, new Value(5));
            bool removed = table.Remove(key), again = table.Remove(key);
            table.AddOrUpdate(key, new Value(6));
            table.AddOrUpdate(key, new Value(7));
            return (removed ? 100 : 0) + (again ? 50 : 0) + (table.TryGetValue(key, out Value v) ? v.Data : -1);
        }

        public static int DuplicateAdd()
        {
            var table = new ConditionalWeakTable<Key, Value>();
            var key = new Key(1);
            table.Add(key, new Value(1));
            try { table.Add(key, new Value(2)); return 0; }
            catch (System.ArgumentException) { return 7; }
        }

        // A key whose hash code was taken before it entered the table is found too.
        public static int HashedFirst()
        {
            var table = new ConditionalWeakTable<Key, Value>();
            var key = new Key(2);
            int hash = RuntimeHelpers.GetHashCode(key);
            table.Add(key, new Value(3));
            return (hash != 0 ? 10 : 0) + (table.TryGetValue(key, out Value v) ? v.Data : 0);
        }

        private static readonly ConditionalWeakTable<Key, Value> s_table = new ConditionalWeakTable<Key, Value>();
        private static Key s_kept;

        // Adds an entry whose value only the table references, and returns a weak reference to that value.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference<Value> AddEntry(bool keepKey)
        {
            var key = new Key(keepKey ? 1 : 2);
            var value = new Value(keepKey ? 11 : 22);
            s_table.Add(key, value);
            if (keepKey) s_kept = key;
            return new WeakReference<Value>(value);
        }

        // Ephemerons: a dependent lives exactly as long as its key. The kept key's value survives a collection; the
        // dropped key's value does not.
        public static int Ephemerons()
        {
            WeakReference<Value> kept = AddEntry(true), dropped = AddEntry(false);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int result = (kept.TryGetTarget(out Value k) ? k.Data * 100 : 0) + (dropped.TryGetTarget(out _) ? 1 : 0);
            return result + (s_table.TryGetValue(s_kept, out Value again) ? again.Data : 0) * 1000;
        }
    }
}
