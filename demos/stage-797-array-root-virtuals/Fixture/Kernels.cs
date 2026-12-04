using System.Runtime.CompilerServices;
using System.Threading;

namespace ArrayRootVirtuals
{
    // #232 rows #1141/#1153: SharedArrayPool<T>.Rent and Return call `buffer.GetHashCode()` (callvirt Object::GetHashCode)
    // on a T[] for their event-source log. Arrays never override Object's virtuals.
    public static class Kernels
    {
        private static int Hash<T>(T[] array) => array.GetHashCode();

        public static int CharArrayHash()
        {
            var chars = new char[4];
            return chars.GetHashCode() == RuntimeHelpers.GetHashCode(chars) && Hash(chars) == RuntimeHelpers.GetHashCode(chars) ? 1 : 0;
        }

        public static int StringArrayHash()
        {
            var strings = new[] { "a" };
            return Hash(strings) == RuntimeHelpers.GetHashCode(strings) ? 2 : 0;
        }

        public static int ArrayEquals()
        {
            int[] a = { 1 }, b = { 1 };
            return (a.Equals(a) ? 10 : 0) + (a.Equals(b) ? 1 : 0) + (a.Equals(null) ? 100 : 0);
        }

        public sealed class Partitions { public int Id; public Partitions(int id) { Id = id; } }

        // SharedArrayPool<T>.CreatePerCorePartitions (#232): `Interlocked.CompareExchange(ref _buckets[i], inst, null) ?? inst`.
        private static Partitions Create(Partitions[] buckets, int index, int id)
        {
            var inst = new Partitions(id);
            return Interlocked.CompareExchange(ref buckets[index], inst, null) ?? inst;
        }

        public static int ElementCompareExchange()
        {
            var buckets = new Partitions[3];
            Partitions first = Create(buckets, 1, 7), second = Create(buckets, 1, 9);
            object[] cells = { "a", null };
            object previous = Interlocked.CompareExchange(ref cells[0], "b", "x");
            int failed = 0;
            try { Create(buckets, 5, 1); } catch (System.IndexOutOfRangeException) { failed = 1000; }
            return first.Id * 100 + second.Id * 10 + (ReferenceEquals(buckets[1], first) ? 1 : 0) +
                ((string)previous == "a" && (string)cells[0] == "a" ? 0 : 5000) + failed;
        }
    }
}
