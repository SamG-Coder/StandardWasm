using System;
using System.Collections;

namespace ArrayBounds
{
    public sealed class Item { public int V; }

    // Array.GetLowerBound/GetUpperBound/GetLength read RuntimeHelpers.GetMultiDimensionalArrayRank (#232 startup row
    // #2654: collection CopyTo implementations check `array.GetLowerBound(0)`).
    public static class Kernels
    {
        private static int Bounds(Array array) =>
            array.GetLowerBound(0) * 1000 + array.GetUpperBound(0) * 10 + array.GetLength(0);

        public static int StringBounds() => Bounds(new string[5]);

        public static int ItemBounds() => Bounds(new Item[3]);

        public static int EmptyBounds() => Bounds(new object[0]) + 7;

        public static int DimensionOutOfRange()
        {
            try { return new string[2].GetLowerBound(1); }
            catch (IndexOutOfRangeException) { return -1; }
        }

        // ArrayList.CopyTo(Array, int) checks the destination's rank and lower bound, as WinForms' collections do.
        public static int ArrayListCopyTo()
        {
            var list = new ArrayList { "a", "bb" };
            var target = new object[3];
            list.CopyTo(target, 1);
            return ((string)target[2]).Length * 10 + (target[0] == null ? 1 : 0);
        }

        private static readonly int[,] Grid = { { 1, 2 }, { 3, 4 } };

        // In a module that builds a rank-2 int array, only Int32/Int64 Array values are ambiguous.
        public static int WithRankTwoArray() => Grid[1, 1] * 100 + Bounds(new Item[2]);
    }
}
