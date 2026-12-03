using System.Runtime.CompilerServices;
using System.Threading;
using ValueReceiverGeometry;

namespace ValueReceiverAddresses;

// Lock.State: a constructor on a local whose argument takes a class field address.
public struct Word
{
    private readonly uint _value;
    public Word(uint value) { _value = value; }
    public bool IsSet => (_value & 1) != 0;
    public uint Value => _value;
    public static uint Negate(uint value) => unchecked(0u - value);
}

// LowLevelLifoSemaphore.Counts: an operator calls Equals on its own parameter's address.
public struct Pair
{
    private readonly int _a, _b;
    public Pair(int a, int b) { _a = a; _b = b; }
    public bool Equals(Pair other) => _a == other._a && _b == other._b;
    public static bool operator ==(Pair left, Pair right) => left.Equals(right);
    public static bool operator !=(Pair left, Pair right) => !left.Equals(right);
    public override bool Equals(object? obj) => obj is Pair other && Equals(other);
    public override int GetHashCode() => _a ^ _b;
}

// RECT(Size): a value constructor reads a value parameter through its address.
public struct Box
{
    public int Left, Top, Right, Bottom;
    public Box(Extent size) { Left = 0; Top = 0; Right = size.Width; Bottom = size.Height; }
}

// System.Drawing.Rectangle(Point, Size): same-assembly getters on parameter addresses.
public struct Offset
{
    private readonly int _x, _y;
    public Offset(int x, int y) { _x = x; _y = y; }
    public int X => _x;
    public int Y => _y;
}

public struct Dims
{
    private readonly int _width, _height;
    public Dims(int width, int height) { _width = width; _height = height; }
    public int Width => _width;
    public int Height => _height;
}

public struct Area
{
    private int _x, _y, _width, _height;
    public Area(Offset origin, Dims size) { _x = origin.X; _y = origin.Y; _width = size.Width; _height = size.Height; }
    public int Sum => _x * 1000 + _y * 100 + _width * 10 + _height;
}

public sealed class Gate
{
    private uint _state = 9;
    // ldloca; ldarg.0; ldflda; ...; call Interlocked.Add; call Word::.ctor
    public int Enter()
    {
        Word word = new Word(Interlocked.Add(ref _state, Word.Negate(4)));
        return word.IsSet ? (int)word.Value : -(int)word.Value;
    }
}

public static class Probe
{
    private static Extent Measure(int scale) => new Extent(3 * scale, 4 * scale);

    // Form.UpdateFormStyles: Size::Equals on a local, across assemblies.
    public static int EqualsOnLocal()
    {
        Extent before = Measure(1);
        Extent after = Measure(1);
        Extent other = Measure(2);
        return (after.Equals(before) ? 10 : 0) + (other.Equals(before) ? 1 : 2);
    }

    // ToolStripDropDownMenu: new Point(1, height - size.Height) into a local.
    public static int ConstructorArgumentAddress()
    {
        Extent size = Measure(2);
        int height = 30;
        Spot spot = new Spot(1, height - size.Height);
        return spot.X * 100 + spot.Y;
    }

    // Lock.State.TryLockAfterSpinLoop.
    public static int ConstructorArgumentFieldAddress()
    {
        var gate = new Gate();
        return gate.Enter() * 100 + gate.Enter();
    }

    // LowLevelLifoSemaphore.Counts.op_Equality.
    public static int OperatorOnParameterAddress()
    {
        var a = new Pair(1, 2);
        var b = new Pair(1, 2);
        var c = new Pair(2, 1);
        return (a == b ? 10 : 0) + (a != c ? 1 : 0);
    }

    // RECT(Size).
    public static int ConstructorParameterAddress()
    {
        var box = new Box(Measure(5));
        return box.Left + box.Top * 10 + box.Right * 100 + box.Bottom * 1000;
    }

    // Rectangle(Point, Size), and new Point(1, h - size.Height) with same-assembly types.
    public static int SameAssemblyParameterAddresses()
    {
        var dims = new Dims(3, 4);
        int height = 9;
        Offset origin = new Offset(1, height - dims.Height);
        return new Area(origin, dims).Sum;
    }

    // Form.UpdateFormStyles reaching Size.Equals(Size) => this == other.
    public static int CopyOfReceiver()
    {
        Extent before = Measure(1);
        Extent after = Measure(1);
        Extent other = Measure(3);
        return (after.Matches(before) ? 10 : 0) + (other.Matches(before) ? 1 : 2);
    }

    // Task.ContingentProperties.UnregisterCancellationCallback: a call on StrongBox<T>.Value's address.
    public static int CallOnGenericClassField()
    {
        var box = new StrongBox<Extent>(Measure(3));
        return box.Value.Width * 10 + box.Value.Height;
    }
}
