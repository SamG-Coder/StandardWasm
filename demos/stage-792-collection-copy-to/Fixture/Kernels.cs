using System;
using System.Collections;
using System.Collections.Generic;

namespace CollectionCopyTo
{
    public interface IShape { int Sides { get; } }
    public class Shape : IShape { public int N; public Shape(int n) { N = n; } public int Sides => N; }
    public sealed class Square : Shape { public Square() : base(4) { } }

    // List<T>.ICollection.CopyTo(Array, int) is Array.Copy(_items, 0, array, index, _size) with an Array-typed
    // destination (#232 startup row #2652: WinForms copies its control and element lists this way).
    public static class Kernels
    {
        private static void CopyTo<T>(List<T> list, Array target, int index) => ((ICollection)list).CopyTo(target, index);

        public static int StringsToStrings()
        {
            var target = new string[4];
            CopyTo(new List<string> { "a", "bb", "ccc" }, target, 1);
            return (target[0] == null ? 1000 : 0) + target[1].Length * 100 + target[2].Length * 10 + target[3].Length;
        }

        public static int StringsToObjects()
        {
            var target = new object[3];
            CopyTo(new List<string> { "x", "yy" }, target, 0);
            return ((string)target[1]).Length * 10 + (target[2] == null ? 1 : 0);
        }

        public static int ShapesToInterfaces()
        {
            var target = new IShape[2];
            CopyTo(new List<Shape> { new Shape(3), new Square() }, target, 0);
            return target[0].Sides * 10 + target[1].Sides;
        }

        public static int SquaresToShapes()
        {
            var target = new Shape[2];
            CopyTo(new List<Square> { new Square() }, target, 1);
            return (target[0] == null ? 100 : 0) + target[1].Sides;
        }

        public static int InterfacesToShapes()
        {
            // A downcast copy: every element must be a Shape.
            var target = new Shape[2];
            CopyTo(new List<IShape> { new Shape(5), new Square() }, target, 0);
            return target[0].N * 10 + target[1].N;
        }

        // A primitive source vector stays a located -2 (decision 0218: packed vectors cannot tell int[] from uint[]).
        public static int RejectIntsToInts()
        {
            var target = new int[3];
            CopyTo(new List<int> { 7, 8 }, target, 1);
            return target[0] * 100 + target[1] * 10 + target[2];
        }

        // The same module also builds a rank-2 int array (decision 0105). Array values of other vectors stay exact:
        // only an Array value that is an Int32/Int64 vector is ambiguous, and that traps instead of guessing.
        private static readonly int[,] Grid = { { 1, 2, 3 }, { 4, 5, 7 } };

        public static int WithRankTwoArray()
        {
            var target = new object[3];
            CopyTo(new List<string> { "p", "qq" }, target, 1);
            Array strings = new string[] { "a", "b", "c", "d" };
            return Grid[1, 2] * 1000 + ((string)target[2]).Length * 100 + strings.Length * 10 + strings.Rank;
        }

        public static int Mismatch()
        {
            // List<T> turns the copy's ArrayTypeMismatchException into ArgumentException.
            try { CopyTo(new List<string> { "s" }, new Shape[1], 0); return 0; }
            catch (ArgumentException) { return 1; }
        }

        public static int TooSmall()
        {
            try { CopyTo(new List<string> { "a", "b" }, new string[2], 1); return 0; }
            catch (ArgumentException) { return 3; }
        }
    }
}
