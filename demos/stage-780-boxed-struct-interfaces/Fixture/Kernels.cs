using System.Collections;
using System.Collections.Generic;

namespace BoxedStructInterfacesFixture
{
    public struct Countdown : IEnumerator<int>
    {
        private int _value;
        public Countdown(int start) { _value = start + 1; }
        public int Current => _value;
        object IEnumerator.Current => _value;
        public bool MoveNext() => --_value > 0;
        public void Reset() { }
        public void Dispose() { _value = -100; }
    }

    public struct Labelled
    {
        public int Value;
        public override string ToString() => "L" + Value;
        public override int GetHashCode() => Value * 3;
    }

    // WinForms' shape (ToolStripPanelRowControlCollection.GetEnumerator): a boxed enumerator handed to a constructor.
    public sealed class Walker
    {
        private readonly IEnumerator<int> _inner;
        public Walker(IEnumerator<int> inner) { _inner = inner; }
        public int Drain() { int sum = 0; while (_inner.MoveNext()) sum = sum * 10 + _inner.Current; return sum; }
    }

    // A closed generic value type boxed to an interface reaches interface dispatch by any route: returned, passed as
    // an argument, stored in an interface field, or produced by CoreLib's own IEnumerable<T>.GetEnumerator.
    public static class Kernels
    {
        private static readonly List<int> Numbers = new List<int> { 4, 5, 6 };
        private static IEnumerator<int> Stored;

        private static IEnumerator<int> ListEnumerator() => Numbers.GetEnumerator();
        private static int Sum(IEnumerator<int> items) { int sum = 0; while (items.MoveNext()) sum = sum * 10 + items.Current; items.Dispose(); return sum; }
        private static int SumAll(IEnumerable<int> items) { int sum = 0; foreach (int item in items) sum = sum * 10 + item; return sum; }
        private static IEnumerator<int> Box(List<int>.Enumerator value) => value;
        private static string Text(object value) => value.ToString();
        private static int Hash(object value) => value.GetHashCode();

        public static int ReturnedListEnumerator() => Sum(ListEnumerator());
        public static int ReturnedUserEnumerator() => Sum(new Walker(new Countdown(3)).Drain() > 0 ? (IEnumerator<int>)new Countdown(2) : null);
        public static int ArgumentToConstructor() => new Walker(Numbers.GetEnumerator()).Drain();
        public static int StoredInInterfaceField() { Stored = new Countdown(4); return Sum(Stored); }
        public static int NonGenericInterface() { IEnumerator e = new Countdown(2); int n = 0; while (e.MoveNext()) n = n * 10 + (int)e.Current; return n; }
        public static int ForeachOverList() => SumAll(new List<int> { 1, 2, 3 });
        public static int ForeachOverHashSet() => SumAll(new HashSet<int> { 7 });
        public static int BoxIsACopy()
        {
            List<int>.Enumerator original = Numbers.GetEnumerator();
            IEnumerator<int> boxed = Box(original);
            boxed.MoveNext();
            boxed.MoveNext();
            original.MoveNext();
            return boxed.Current * 10 + original.Current;
        }
        public static int RootToString() => Text(new Labelled { Value = 7 }).Length * 10 + Text(new Labelled { Value = 42 }).Length;
        public static int RootGetHashCode() => Hash(new Labelled { Value = 5 });
    }
}
