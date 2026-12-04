using System.Collections;
using System.Collections.Generic;

namespace BoxedInterfaceReturns
{
    // A class enumerator, which compiles.
    public sealed class CountingEnumerator : IEnumerator<int>
    {
        private readonly int _limit;
        private int _position = -1;
        public CountingEnumerator(int limit) { _limit = limit; }
        public int Current => _position;
        object IEnumerator.Current => _position;
        public bool MoveNext() => ++_position < _limit;
        public void Reset() => _position = -1;
        public void Dispose() { }
    }

    // A two-parameter generic collection whose nested struct enumerator is returned boxed as the interface.
    public sealed class Bag<TKey, TValue>
    {
        private readonly int _count;
        public Bag(int count) { _count = count; }

        private struct Enumerator : IEnumerator<KeyValuePair<TKey, TValue>>
        {
            private readonly int _count;
            private int _index;
            public Enumerator(int count) { _count = count; _index = -1; }
            public KeyValuePair<TKey, TValue> Current => new KeyValuePair<TKey, TValue>(default, default);
            object IEnumerator.Current => Current;
            public bool MoveNext() => ++_index < _count;
            public void Reset() => _index = -1;
            public void Dispose() { }
        }

        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => new Enumerator(_count);
    }

    public static class Kernels
    {
        private static IEnumerator<int> Counting(int limit) => new CountingEnumerator(limit);

        private static int Sum(IEnumerator<int> items) { int sum = 0; while (items.MoveNext()) sum += items.Current; return sum; }

        public static int ClassEnumeratorReturn() => Sum(Counting(5));
        // SortedList<TKey,TValue>.GetEnumerator's shape (System.Collections 495 IL 0x0C).
        public static int RejectBoxedStructReturn()
        {
            IEnumerator<KeyValuePair<int, int>> items = new Bag<int, int>(3).GetEnumerator();
            int sum = 0;
            while (items.MoveNext()) sum += items.Current.Value;
            return sum;
        }
    }
}
