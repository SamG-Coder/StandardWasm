using System.Collections;
using System.Collections.Generic;

namespace BoxedInterfaceArguments
{
    public interface IElement { }
    public sealed class Item : IElement { }

    public sealed class Walker
    {
        private readonly IEnumerator _inner;
        public Walker(IEnumerator inner) { _inner = inner; }
        public int Count() { int n = 0; while (_inner.MoveNext()) n++; return n; }
    }

    // A class enumerator, which compiles.
    public sealed class CountingEnumerator : IEnumerator
    {
        private readonly int _limit;
        private int _position = -1;
        public CountingEnumerator(int limit) { _limit = limit; }
        public object Current => _position;
        public bool MoveNext() => ++_position < _limit;
        public void Reset() => _position = -1;
    }

    public static class Kernels
    {
        private static readonly List<IElement> Inner = new List<IElement> { new Item(), new Item(), new Item() };

        // ToolStripPanelRowControlCollection.GetEnumerator's shape: box List<T>.Enumerator, pass it as IEnumerator.
        private static Walker Wrap() => new Walker(Inner.GetEnumerator());

        public static int ClassEnumerator() => new Walker(new CountingEnumerator(4)).Count();
        public static int RejectBoxedEnumerator() => Wrap().Count();
        public static int RejectEmptyWalk() => Wrap() == null ? 1 : 0;
    }
}
