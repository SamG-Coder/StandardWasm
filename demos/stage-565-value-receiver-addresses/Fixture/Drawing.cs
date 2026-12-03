using System.Drawing;

namespace ValueReceiverAddresses;

// The census sites themselves, through the real System.Drawing.Primitives value types.
public static class DrawingProbe
{
    private static Size Measure(int scale) => new Size(3 * scale, 4 * scale);

    // ToolStripDropDownMenu.UpdateScrollButtonLocations: new Point(1, h - size.Height),
    // then Rectangle(Point, Size).
    public static int RectangleFromPointAndSize()
    {
        Size size = Measure(2);
        int height = 30;
        Point location = new Point(1, height - size.Height);
        var bounds = new Rectangle(location, size);
        return bounds.X * 1000 + bounds.Y * 100 + bounds.Width * 10 + bounds.Height;
    }
}
