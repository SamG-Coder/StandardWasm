using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ValueArraysAsCollectionsFixture
{
    public struct Point
    {
        public int X, Y;
        public Point(int x, int y) { X = x; Y = y; }
    }

    public enum Color { Red, Green, Blue }
    public enum Small : byte { Low = 1, High = 250 }
    public enum Wide : long { Far = 1L << 40 }

    // Stage 822 (#232, swarm G4; List<T>.AddRange's ICollection<T> site on the startup trace). Struct and enum arrays as
    // IList<T>, ICollection<T>, IReadOnlyList<T> and IEnumerable<T> run SZArrayHelper's members (Stage 820 covered
    // primitive, string and class arrays), and `ldelem/stelem T` with an enum T loads and stores the underlying integer,
    // which List<TEnum> itself needs.
    public static class Kernels
    {
        public static int StructCount() { ICollection<Point> collection = new[] { new Point(1, 2), new Point(3, 4) }; return collection.Count; }

        public static int StructIndexer() { IList<Point> list = new[] { new Point(1, 2), new Point(3, 4) }; return list[1].Y; }

        public static int StructStore()
        {
            var array = new[] { new Point(1, 2) };
            IList<Point> list = array;
            list[0] = new Point(7, 8);
            return array[0].X * 10 + array[0].Y;
        }

        public static int StructAddRange()
        {
            var list = new List<Point>();
            list.AddRange(new[] { new Point(5, 6), new Point(7, 8) });
            return list.Count * 10 + list[1].X;
        }

        public static int StructEnumerate()
        {
            IEnumerable<Point> points = new[] { new Point(1, 0), new Point(2, 0) };
            int sum = 0;
            foreach (Point point in points) sum += point.X;
            return sum;
        }

        public static int StructCopyTo()
        {
            ICollection<Point> collection = new[] { new Point(9, 1) };
            var target = new Point[2];
            collection.CopyTo(target, 1);
            return target[1].X * 10 + target[0].X;
        }

        public static int StructReadOnly() { var view = Array.AsReadOnly(new[] { new Point(1, 1), new Point(2, 3) }); return view.Count * 10 + view[1].Y; }

        public static int EnumList()
        {
            var list = new List<Color> { Color.Blue };
            list.Add(Color.Green);
            list[0] = Color.Red;
            return (int)list[0] * 100 + (int)list[1] * 10 + list.Count;
        }

        public static int EnumAddRange()
        {
            var list = new List<Color>();
            list.AddRange(new[] { Color.Blue, Color.Green });
            return (int)list[0] * 10 + list.Count;
        }

        public static int EnumArrayAsList() { IList<Color> list = new[] { Color.Blue, Color.Green }; return (int)list[0] * 10 + list.Count; }

        public static int NarrowAndWideEnums()
        {
            var small = new List<Small> { Small.High };
            var wide = new List<Wide> { Wide.Far };
            return (int)small[0] + (int)((long)wide[0] >> 40) * 1000;
        }

        public static int EnumEnumerate()
        {
            IEnumerable<Color> colors = new[] { Color.Green, Color.Blue };
            int result = 0;
            foreach (Color color in colors) result = result * 10 + (int)color;
            return result;
        }
    }
}
