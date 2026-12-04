using System;
using System.Collections.Generic;

namespace ClassElementLocations
{
    // The element type TableLayout sorts: a sealed class.
    public sealed class Cell
    {
        public int Column;
        public int Span;
        public Cell(int column, int span) { Column = column; Span = span; }
    }

    // An unsealed element type: `ldelema Node` on a Node[] is exact as well.
    public class Node
    {
        public int Value;
        public Node(int value) { Value = value; }
    }

    public sealed class Derived : Node
    {
        public Derived(int value) : base(value) { }
    }

    public sealed class CellComparer : IComparer<Cell>
    {
        public int Compare(Cell x, Cell y) => x.Column != y.Column ? x.Column - y.Column : x.Span - y.Span;
    }

    // The shape of System.Windows.Forms.Layout.TableLayout.SorterObjectArray: an introsort-era quicksort whose
    // swaps are `(keys[i], keys[j]) = (keys[j], keys[i])`, which C# emits as two `ldelema Cell` and two `stind.ref`,
    // one address held in a ref local and the other on the stack.
    public struct Sorter
    {
        private readonly Cell[] keys;
        private readonly IComparer<Cell> comparer;

        public Sorter(Cell[] keys, IComparer<Cell> comparer)
        {
            this.keys = keys;
            this.comparer = comparer;
        }

        internal void SwapIfGreater(int a, int b)
        {
            if (a != b && comparer.Compare(keys[a], keys[b]) > 0)
                (keys[a], keys[b]) = (keys[b], keys[a]);
        }

        internal void QuickSort(int left, int right)
        {
            do
            {
                int i = left;
                int j = right;
                int middle = i + ((j - i) >> 1);
                SwapIfGreater(i, middle);
                SwapIfGreater(i, j);
                SwapIfGreater(middle, j);
                Cell x = keys[middle];
                do
                {
                    while (comparer.Compare(keys[i], x) < 0) i++;
                    while (comparer.Compare(x, keys[j]) < 0) j--;
                    if (i > j) break;
                    if (i < j) (keys[i], keys[j]) = (keys[j], keys[i]);
                    i++;
                    j--;
                }
                while (i <= j);
                if (j - left <= right - i)
                {
                    if (left < j) QuickSort(left, j);
                    left = i;
                }
                else
                {
                    if (i < right) QuickSort(i, right);
                    right = j;
                }
            }
            while (left < right);
        }
    }

    public static class Kernels
    {
        private static int Pack(Cell[] cells)
        {
            int packed = 0;
            foreach (Cell cell in cells) packed = packed * 10 + cell.Column;
            return packed * 10 + cells[0].Span;
        }

        // TableLayout's sort of its cells by column, with a tie on column 3 broken by span.
        public static int SortCells()
        {
            var cells = new[] { new Cell(5, 1), new Cell(3, 2), new Cell(8, 1), new Cell(1, 4), new Cell(3, 1),
                new Cell(7, 1), new Cell(2, 3) };
            new Sorter(cells, new CellComparer()).QuickSort(0, cells.Length - 1);
            return Pack(cells) * 10 + cells[2].Span;
        }

        // A ref local into the array: a read, a write through it, then the element seen through the array.
        public static int RefLocalWrite()
        {
            var cells = new[] { new Cell(1, 1), new Cell(2, 2), new Cell(3, 3) };
            ref Cell slot = ref cells[1];
            int before = slot.Column;
            slot = new Cell(9, 4);
            return before * 100 + cells[1].Column * 10 + cells[1].Span;
        }

        // Writing null through the location, then reading it back as null.
        public static int NullThroughLocation()
        {
            var cells = new[] { new Cell(1, 1), new Cell(2, 2) };
            ref Cell slot = ref cells[0];
            slot = null;
            return (cells[0] == null ? 10 : 0) + (slot == null ? 1 : 0);
        }

        // An unsealed element type holding a derived instance.
        public static int UnsealedElements()
        {
            var nodes = new Node[] { new Node(4), new Derived(6) };
            (nodes[0], nodes[1]) = (nodes[1], nodes[0]);
            return nodes[0].Value * 10 + nodes[1].Value + (nodes[0] is Derived ? 100 : 0);
        }

        // The element address is checked at the ldelema, before the stored value is evaluated.
        public static int IndexCheckedFirst()
        {
            var cells = new[] { new Cell(1, 1) };
            int evaluated = 0;
            try
            {
                ref Cell slot = ref cells[3];
                evaluated = 1;
                slot = new Cell(2, 2);
            }
            catch (IndexOutOfRangeException)
            {
                return 20 + evaluated;
            }
            return evaluated;
        }

        public static int NullArray()
        {
            Cell[] cells = null;
            try
            {
                ref Cell slot = ref cells[0];
                slot = new Cell(2, 2);
            }
            catch (NullReferenceException)
            {
                return 30;
            }
            return 0;
        }

        // A class-element location in one body and an object-cell T& (a class-typed local's address) in the same body.
        public static int MixedBackings()
        {
            var cells = new[] { new Cell(1, 1), new Cell(2, 2) };
            Cell local = new Cell(5, 5);
            ref Cell element = ref cells[0];
            element = new Cell(7, 7);
            ref Cell cell = ref local;
            cell = new Cell(6, 6);
            return cells[0].Column * 10 + local.Column;
        }

        private static void Replace(ref Cell target, Cell value) => target = value;

        // Passing the element location to a callee would carry the T[] owner where callees expect the object cell.
        public static int RejectEscapingLocation()
        {
            var cells = new[] { new Cell(1, 1), new Cell(2, 2) };
            Replace(ref cells[1], new Cell(8, 8));
            return cells[1].Column;
        }
    }
}
