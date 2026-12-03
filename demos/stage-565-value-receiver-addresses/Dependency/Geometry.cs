namespace ValueReceiverGeometry;

// Read-only value methods in another assembly, as System.Drawing.Size and Point
// are to System.Windows.Forms. Callers reach them through MemberRefs.
public struct Extent
{
    private readonly int _width, _height;
    public Extent(int width, int height) { _width = width; _height = height; }
    public int Width => _width;
    public int Height => _height;
    public bool Equals(Extent other) => _width == other._width && _height == other._height;
    // System.Drawing.Size.Equals(Size) is `this == other`: ldarg.0; ldobj Extent.
    public bool Matches(Extent other) => this == other;
    public static bool operator ==(Extent left, Extent right) => left._width == right._width && left._height == right._height;
    public static bool operator !=(Extent left, Extent right) => !(left == right);
    public override bool Equals(object? obj) => obj is Extent other && Equals(other);
    public override int GetHashCode() => _width ^ _height;
}

public struct Spot
{
    private int _x, _y;
    public Spot(int x, int y) { _x = x; _y = y; }
    public int X => _x;
    public int Y => _y;
}
