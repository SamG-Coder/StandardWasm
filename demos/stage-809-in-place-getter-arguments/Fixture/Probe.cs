using System.Drawing;

namespace InPlaceGetters
{
    // A value rebuilt in place from its own getters: `size = new Size(size.Width + 1, size.Height + 1)` compiles to
    // ldloca size; ldloca size; call get_Width; ...; call Size::.ctor (#232: ButtonBaseAdapter.LayoutOptions.
    // LayoutTextAndImage @0xc6; Stage 807). The getters read the old value before the constructor writes it.
    public struct Box
    {
        private readonly int _width, _height;
        public Box(int width, int height) { _width = width; _height = height; }
        public int Width => _width;
        public int Height => _height;
        public int Area() => _width * _height;
    }

    public static class Probe
    {
        public static int LibraryGrow()
        {
            var box = new Box(3, 4);
            box = new Box(box.Width + 1, box.Height + 1);
            return box.Width * 100 + box.Height;
        }

        // A getter, a method and a constant mixed into the same rebuild, then rebuilt again.
        public static int LibraryMixed()
        {
            var box = new Box(5, -2);
            box = new Box(box.Area(), 7);
            box = new Box(box.Height, box.Width - 1);
            return box.Width * 1000 + box.Height;
        }

        public static int DrawingSize()
        {
            var size = new Size(10, 20);
            size = new Size(size.Width + 1, size.Height + 1);
            return size.Width * 1000 + size.Height;
        }

        public static int DrawingRectangle()
        {
            var bounds = new Rectangle(1, 2, 30, 40);
            bounds = new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
            return bounds.X + bounds.Y * 10 + bounds.Width * 100 + bounds.Height * 10000;
        }

        // The same on a parameter (ControlPaint.PaintTableCellBorder @0x14f: `bound = new Rectangle(bound.X + 1, ...)`).
        private static int Shrink(Rectangle bound)
        {
            bound = new Rectangle(bound.X + 1, bound.Y + 1, bound.Width - 1, bound.Height - 1);
            return bound.X + bound.Y * 10 + bound.Width * 100 + bound.Height * 10000;
        }

        public static int DrawingParameter() => Shrink(new Rectangle(3, 4, 50, 60));

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { LibraryGrow(), LibraryMixed(), DrawingSize(), DrawingRectangle(), DrawingParameter() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
