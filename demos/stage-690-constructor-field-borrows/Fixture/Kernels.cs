using System;

namespace ConstructorFieldBorrows
{
    public struct PaintInfo
    {
        public int left, top, right, bottom;
    }

    public struct BlockingInfo
    {
        public int depth;
        public object last;

        public void Push(object owner)
        {
            depth++;
            last = owner;
        }

        public void Pop()
        {
            depth--;
            last = null;
        }
    }

    // CsWin32's BeginPaintScope constructor: `HDC = PInvoke.BeginPaint(hwnd, out _paintStruct)`.
    public readonly ref struct PaintScope
    {
        private readonly PaintInfo _paintStruct;
        public readonly int Hdc;

        public PaintScope(int window)
        {
            Hdc = BeginPaint(window, out _paintStruct);
        }

        static int BeginPaint(int window, out PaintInfo paint)
        {
            paint = default;
            paint.left = window;
            paint.right = window * 2;
            paint.bottom = 3;
            return window + 1;
        }

        static int EndPaint(in PaintInfo paint) => paint.left + paint.right + paint.bottom;

        public int Dispose() => EndPaint(in _paintStruct) * 100 + Hdc;
    }

    // ThreadBlockingInfo.Scope's constructor: `_info.Push(owner)` on its own field.
    public ref struct BlockingScope
    {
        private BlockingInfo _info;
        private object _owner;

        public BlockingScope(object owner)
        {
            _info = default;
            _owner = owner;
            _info.Push(owner);
        }

        public int Depth => _info.depth;
        public bool HasLast => _info.last != null;

        public void Dispose()
        {
            if (_owner != null)
            {
                _info.Pop();
                _owner = null;
            }
        }
    }

    // An ordinary struct whose constructor lends a field to two calls in a row, reading it in between.
    public struct Counter
    {
        private BlockingInfo _info;
        public readonly int Seen;

        public Counter(object owner)
        {
            _info = default;
            _info.Push(owner);
            Seen = _info.depth * 10;
            _info.Push(owner);
        }

        public int Depth => _info.depth;
    }

    // A lend inside a try region: a handler in the constructor could observe a write the callee made before it threw,
    // so this stays diagnosed (-2).
    public struct Guarded
    {
        private BlockingInfo _info;

        public Guarded(object owner)
        {
            _info = default;
            try { _info.Push(owner); }
            catch (InvalidOperationException) { }
        }

        public int Depth => _info.depth;
    }

    // Stage 690 (#329 lane C3b): a value constructor lends one of its own struct fields to a direct call (`out`
    // argument or instance receiver). Decision 0075's receiver-in, value-out ABI keeps `this` in the frame, so the
    // call gets a cell with the field's value, and the cell is written back into the constructor's value on return.
    public static class Kernels
    {
        public static int OutFieldInConstructor()
        {
            var scope = new PaintScope(4);
            return scope.Dispose();
        }

        public static int ReceiverFieldInConstructor()
        {
            var scope = new BlockingScope("owner");
            int before = scope.Depth * 10 + (scope.HasLast ? 1 : 0);
            scope.Dispose();
            return before * 100 + scope.Depth * 10 + (scope.HasLast ? 1 : 0);
        }

        public static int TwoLendsWithReadBetween()
        {
            var counter = new Counter("owner");
            return counter.Seen + counter.Depth;
        }

        public static int RejectLendInTryRegion()
        {
            var guarded = new Guarded("owner");
            return guarded.Depth;
        }
    }
}
