using System;

namespace PaintSpanPins
{
    // System.Drawing.Common's paint-path shapes (#232, Lane D's triage of Stage 852's trap list):
    // - SystemPens.FromSystemColor: callvirt IDictionary<object, object>.TryGetValue(key, out object) into a local;
    // - Graphics.DrawLines(Pen, ReadOnlySpan<Point>): `fixed (Point* p = points)` over a span parameter, the pointer
    //   handed to a reader (GdipDrawLinesI);
    // - Graphics.FillRectangles(Brush, Rectangle[]): rects.AsSpan(), Span<Rectangle> -> ReadOnlySpan<Rectangle>.
    public struct Pt
    {
        public int X, Y;
        public Pt(int x, int y) { X = x; Y = y; }
    }

    public struct Box
    {
        public int X, Y, Width, Height;
        public Box(int x, int y, int w, int h) { X = x; Y = y; Width = w; Height = h; }
    }

    // IDictionary<TKey, TValue>.TryGetValue's shape: an interface slot `bool TryGetValue(TKey, out TValue)`.
    public interface IStore<TKey, TValue>
    {
        bool TryGetValue(TKey key, out TValue value);
        void Set(TKey key, TValue value);
    }

    // Implements the slot with its own type parameters (`out TValue`, as Dictionary<TKey, TValue> does).
    public sealed class Store<TKey, TValue> : IStore<TKey, TValue> where TKey : class
    {
        private TKey? key;
        private TValue value = default!;
        public bool TryGetValue(TKey k, out TValue v)
        {
            if (key != null && ReferenceEquals(key, k)) { v = value; return true; }
            v = default!;
            return false;
        }
        public void Set(TKey k, TValue v) { key = k; value = v; }
    }

    // Implements IStore<object, object> with concrete types (`out object`): the slot's `out !1` matches only once !1 is
    // substituted, which System.Drawing's SystemPens.FromSystemColor needs (IDictionary<object, object>.TryGetValue).
    public sealed class SingleSlot : IStore<object, object>
    {
        private object? key, value;
        public bool TryGetValue(object k, out object v)
        {
            if (key != null && ReferenceEquals(key, k)) { v = value!; return true; }
            v = null!;
            return false;
        }
        public void Set(object k, object v) { key = k; value = v; }
    }

    public static unsafe class Probe
    {
        // Used elsewhere in the program, so the dispatch sees both implementations.
        public static int SingleSlotUse()
        {
            IStore<object, object> slot = new SingleSlot();
            slot.Set(s_key, s_key);
            return slot.TryGetValue(s_key, out object? v) && ReferenceEquals(v, s_key) ? 1 : 0;
        }

        private static readonly object s_key = new object();

        // The native reader's role: sums what it reads through the pointer and never writes.
        private static int ReadPoints(Pt* points, int count)
        {
            int total = 0;
            for (int i = 0; i < count; i++) total = total * 31 + points[i].X * 7 + points[i].Y;
            return total;
        }

        private static int ReadBoxes(Box* boxes, int count)
        {
            int total = 0;
            for (int i = 0; i < count; i++) total = total * 31 + boxes[i].X + boxes[i].Width * 3 + boxes[i].Height * 5;
            return total;
        }

        private static int DrawLines(ReadOnlySpan<Pt> points)
        {
            fixed (Pt* p = points)
            {
                return ReadPoints(p, points.Length);
            }
        }

        private static int FillRectangles(ReadOnlySpan<Box> rects)
        {
            fixed (Box* p = rects)
            {
                return ReadBoxes(p, rects.Length);
            }
        }

        private static int FillRectangles(Box[] rects) => FillRectangles(rects.AsSpan());

        // A store per thread, as Gdip.ThreadData's IDictionary<object, object>.
        private static IStore<object, object> ThreadData() => s_data ??= new Store<object, object>();
        private static IStore<object, object>? s_data;

        private static int[] FromSystemColor(int index)
        {
            if (!ThreadData().TryGetValue(s_key, out object? cached) || cached is not int[] pens)
            {
                pens = new int[4];
                ThreadData().Set(s_key, pens);
            }
            pens[index] += index + 1;
            return pens;
        }

        // TryGetValue through the interface: a miss, then hits on the cached array.
        public static int DictionaryOut()
        {
            int[] first = FromSystemColor(1) ?? new int[0];
            if (SingleSlotUse() != 1) return -1;
            int[] second = FromSystemColor(2);
            return (ReferenceEquals(first, second) ? 1000 : 0) + second[1] * 10 + second[2];
        }

        // Graphics.DrawLines(Pen, Point[]): points.AsSpan() passed as a ReadOnlySpan<Point>, and an empty span.
        private static int DrawLines(Pt[] points) => DrawLines(points.AsSpan());

        public static int PinnedPoints()
        {
            Pt[] array = { new Pt(1, 2), new Pt(3, 4), new Pt(5, 6) };
            return DrawLines(array) % 100000 + DrawLines(default(ReadOnlySpan<Pt>)) * 3;
        }

        // Graphics.FillRectangles(Brush, Rectangle[]): rects.AsSpan() -> ReadOnlySpan<Rectangle>, then the same pin.
        public static int PinnedBoxes()
        {
            Box[] boxes = { new Box(1, 2, 3, 4), new Box(5, 6, 7, 8) };
            Box[] one = { new Box(9, 10, 11, 12) };
            return FillRectangles(boxes) + FillRectangles(one) * 1000;
        }
    }
}
