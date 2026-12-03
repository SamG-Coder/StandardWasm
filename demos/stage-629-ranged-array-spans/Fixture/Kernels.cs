using System;

namespace RangedArraySpans
{
    public struct Point
    {
        public int X, Y;
        public Point(int x, int y) { X = x; Y = y; }
    }

    public static class Kernels
    {
        private static int Lengths(ReadOnlySpan<string> values)
        {
            int total = 0;
            for (int i = 0; i < values.Length; i++) total = total * 10 + values[i].Length;
            return total;
        }

        // String.JoinCore's `new ReadOnlySpan<string>(value, startIndex, count)`.
        public static int StringSlice() => Lengths(new ReadOnlySpan<string>(new[] { "a", "bb", "ccc", "dddd" }, 1, 2)) * 10 +
            new ReadOnlySpan<string>(new[] { "x" }, 1, 0).Length;

        public static int StringBounds()
        {
            int result = 0;
            string[] values = { "a", "bb" };
            try { new ReadOnlySpan<string>(values, 1, 2).Length.GetHashCode(); } catch (ArgumentOutOfRangeException) { result += 1; }
            try { new ReadOnlySpan<string>(values, 3, 0).Length.GetHashCode(); } catch (ArgumentOutOfRangeException) { result += 10; }
            try { new ReadOnlySpan<string>(values, -1, 1).Length.GetHashCode(); } catch (ArgumentOutOfRangeException) { result += 100; }
            return result;
        }

        public static int NullArrays()
        {
            int result = new ReadOnlySpan<string>(null, 0, 0).IsEmpty ? 1 : 0;
            try { new ReadOnlySpan<string>(null, 0, 1).Length.GetHashCode(); } catch (ArgumentOutOfRangeException) { result += 10; }
            try { new Span<Point>(null, 1, 0).Length.GetHashCode(); } catch (ArgumentOutOfRangeException) { result += 100; }
            return result + (new Span<Point>(null, 0, 0).Length == 0 ? 1000 : 0);
        }

        // A value span aliases its array: writes through the slice land in the array.
        private static int Write(Span<Point> span)
        {
            span[0].X = 30;
            span[1].X = 50;
            span[1].Y = 60;
            return span.Length;
        }

        public static int ValueSlice()
        {
            var points = new[] { new Point(1, 2), new Point(3, 4), new Point(5, 6), new Point(7, 8) };
            int length = Write(new Span<Point>(points, 1, 2));
            int sum = 0;
            foreach (Point p in points) sum = sum * 100 + p.X + p.Y;
            return sum + length;
        }

        public static int ValueBounds()
        {
            var points = new Point[3];
            try { new Span<Point>(points, 2, 2).Length.GetHashCode(); } catch (ArgumentOutOfRangeException) { return 7; }
            return -7;
        }
    }
}
