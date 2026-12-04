using System;

namespace BranchedConstructorArguments
{
    [Flags]
    public enum Anchors { None = 0, Top = 1, Bottom = 2, Left = 4, Right = 8 }

    public struct Extent
    {
        private int width, height;
        public Extent(int width, int height) { this.width = width; this.height = height; }
        public int Width { get => width; set => width = value; }
        public int Height { get => height; set => height = value; }
    }

    public struct Box
    {
        private int x, y, width, height;
        public Box(int x, int y, int width, int height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public int X => x;
        public int Y => y;
        public int Width => width;
        public int Height => height;
    }

    public struct Strip
    {
        private int minSize;
        public Strip(int minSize) { this.minSize = minSize; }
        public int MinSize => minSize;
    }

    public static class Kernels
    {
        private const Anchors Horizontal = Anchors.Left | Anchors.Right;
        private const Anchors Vertical = Anchors.Top | Anchors.Bottom;

        // WinForms' LayoutUtils.Stretch: `new Size(cond ? a.Width : b.Width, cond ? a.Height : b.Height)` written in
        // place, so the local's address is pending across two compare-branch diamonds whose arms call getters.
        private static Extent Stretch(Extent stretchThis, Extent withinThis, Anchors anchors)
        {
            Extent stretched = new Extent(
                (anchors & Horizontal) == Horizontal ? withinThis.Width : stretchThis.Width,
                (anchors & Vertical) == Vertical ? withinThis.Height : stretchThis.Height);
            if (stretched.Width > withinThis.Width) stretched.Width = withinThis.Width;
            if (stretched.Height > withinThis.Height) stretched.Height = withinThis.Height;
            return stretched;
        }

        public static int StretchAnchors()
        {
            var small = new Extent(3, 4);
            var large = new Extent(7, 9);
            int packed = 0;
            foreach (Anchors anchors in new[] { Anchors.None, Horizontal, Vertical, Horizontal | Vertical, Anchors.Left })
            {
                Extent result = Stretch(small, large, anchors);
                packed = packed * 100 + result.Width * 10 + result.Height;
            }
            return packed;
        }

        // A stretch bounded by the smaller extent: the clamps after the construction run too.
        public static int StretchClamped()
        {
            Extent result = Stretch(new Extent(8, 2), new Extent(5, 6), Horizontal | Vertical);
            return result.Width * 10 + result.Height;
        }

        // TableLayoutPanel.OnPaintBackground: `new Rectangle(x, y, columns[i].MinSize, rows[j].MinSize)` in place,
        // with struct array element addresses and getter calls among the arguments.
        private static Box Cell(Strip[] columns, Strip[] rows, int column, int row, int x, int y)
        {
            Box cell = new Box(x, y, columns[column].MinSize, rows[row].MinSize);
            return cell;
        }

        public static int StripCells()
        {
            var columns = new[] { new Strip(10), new Strip(20), new Strip(30) };
            var rows = new[] { new Strip(4), new Strip(5) };
            int packed = 0;
            for (int column = 0; column < columns.Length; column++)
            {
                Box cell = Cell(columns, rows, column, column % 2, column, column + 1);
                packed = packed * 1000 + cell.X * 100 + cell.Width + cell.Height - cell.Y;
            }
            return packed;
        }

        // The element addresses' index checks run in argument order, before the constructor.
        public static int StripIndexChecked()
        {
            var columns = new[] { new Strip(10) };
            var rows = new[] { new Strip(4) };
            Box cell = new Box(1, 1, 1, 1);
            try
            {
                cell = Cell(columns, rows, 0, 3, 2, 2);
            }
            catch (IndexOutOfRangeException)
            {
                return 40 + cell.X;
            }
            return 0;
        }

        public static int StripNullArray()
        {
            try
            {
                Cell(null, new[] { new Strip(4) }, 0, 0, 1, 1);
            }
            catch (NullReferenceException)
            {
                return 50;
            }
            return 0;
        }
    }
}
