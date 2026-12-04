using System.Drawing;

namespace NativeSlots
{
    // A struct local built in place by a constructor with arguments while its address also escapes as a native pointer:
    // TextExtensions.MeasureText does `RECT rect = new RECT(proposedSize)` and then passes &rect to DrawTextEx (#232,
    // @0x5f; Stage 871).
    public struct Area
    {
        public int Left, Top, Right, Bottom;

        public Area(int width, int height)
        {
            Left = 0;
            Top = 0;
            Right = width;
            Bottom = height;
        }

        public Area(Size size) : this(size.Width, size.Height) { }

        public int Width => Right - Left;
    }

    public static class Probe
    {
        private static unsafe void Grow(Area* area)
        {
            area->Right += 5;
            area->Top = -1;
        }

        public static unsafe int Measure()
        {
            Area area = new Area(10, 20);
            Grow(&area);
            return area.Right * 1000 + area.Bottom * 10 + area.Top;
        }

        // Built twice: the second construction replaces the bytes the native call wrote.
        public static unsafe int Rebuild()
        {
            Area area = new Area(3, 4);
            Grow(&area);
            int first = area.Width;
            area = new Area(first + 1, 9);
            Grow(&area);
            return first * 100000 + area.Right * 100 + area.Bottom + area.Top * 7;
        }

        public static unsafe int FromSize()
        {
            var size = new Size(31, 47);
            Area area = new Area(size);
            Grow(&area);
            return area.Width * 1000 + area.Bottom;
        }

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { Measure(), Rebuild(), FromSize() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
