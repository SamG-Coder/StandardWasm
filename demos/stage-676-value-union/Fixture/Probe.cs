using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ValueUnion
{
    // The shape of System.Private.Windows.Core's System.Value (WinForms PropertyStore): an object plus an
    // explicit-layout union, built by Create<T> with `typeof(T) == typeof(X)` tests and
    // Unsafe.As<T, X>(ref Unsafe.AsRef(in value)) over the argument's address (Stage 676).
    [StructLayout(LayoutKind.Explicit)]
    public struct Union
    {
        [FieldOffset(0)] public bool Boolean;
        [FieldOffset(0)] public byte Byte;
        [FieldOffset(0)] public int Int32;
        [FieldOffset(0)] public ulong UInt64;
        [FieldOffset(0)] public PackedColor PackedColor;
        [FieldOffset(0)] public ColorState ColorState;
    }

    public struct Color
    {
        public int A, R, G, B;
        public Color(int a, int r, int g, int b) { A = a; R = r; G = g; B = b; }
    }

    // A struct of exactly one scalar, as System.Value's PackedColor (a uint) is.
    public readonly struct PackedColor
    {
        private readonly uint _argb;
        private PackedColor(uint argb) { _argb = argb; }

        public static bool TryCreate(in Color color, out PackedColor packed)
        {
            if (color.A < 0) { packed = default; return false; }
            packed = new PackedColor((uint)(color.A << 24 | color.R << 16 | color.G << 8 | color.B));
            return true;
        }

        public int Extract() => (int)_argb;
    }

    // System.Value's real PackedColor shape: three scalars packed into the union's eight bytes.
    public readonly struct ColorState
    {
        private readonly int _argb;
        private readonly short _knownColor, _state;
        public ColorState(int argb, short knownColor, short state) { _argb = argb; _knownColor = knownColor; _state = state; }
        public int Extract() => _argb ^ _knownColor * 7 ^ _state * 131;
    }

    public struct Point { public int X, Y; public Point(int x, int y) { X = x; Y = y; } }

    public readonly struct Value
    {
        private static readonly object BoolFlag = new object(), ByteFlag = new object(), IntFlag = new object(),
            PointFlag = new object();
        private readonly object _object;
        private readonly Union _union;

        public Value(bool value) { _object = BoolFlag; _union = default; _union.Boolean = value; }
        public Value(byte value) { _object = ByteFlag; _union = default; _union.Byte = value; }
        public Value(int value) { _object = IntFlag; _union = default; _union.Int32 = value; }
        public Value(object value) { _object = value; _union = default; }

        // System.Value's Color constructor: `_union.PackedColor = packed` stores a single-scalar member struct.
        public Value(Color color)
        {
            _union = default;
            if (PackedColor.TryCreate(in color, out PackedColor packed))
            {
                _object = IntFlag;
                _union.PackedColor = packed;
                return;
            }
            _object = color;
        }

        // The real System.Value(Color): `_union.PackedColor = packed` with a three-field packed struct.
        public Value(Color color, short knownColor)
        {
            _union = default;
            var state = new ColorState(color.A << 24 | color.R << 16 | color.G << 8 | color.B, knownColor, -2);
            _object = IntFlag;
            _union.ColorState = state;
        }

        // System.Value keeps a Point's eight bytes in the union and reads them back with TryGetValue<Point>.
        public Value(Point point)
        {
            ulong bits = (uint)point.X | (ulong)(uint)point.Y << 32;
            _object = PointFlag;
            _union = default;
            _union.UInt64 = bits;
        }

        // System.Value.TryGetValue<T>'s Point branch @0x25b: `value = Unsafe.As<Union, T>(ref Unsafe.AsRef(in _union))`.
        public bool TryGet<T>(out T value)
        {
            if (typeof(T) == typeof(Point) && _object == PointFlag)
            {
                value = Unsafe.As<Union, T>(ref Unsafe.AsRef(in _union));
                return true;
            }
            value = default;
            return false;
        }

        // System.Value's (object, ulong) constructor: the union is skipped, then written as a whole ulong.
        public Value(object value, ulong bits) { Unsafe.SkipInit(out _union); _object = value; _union.UInt64 = bits; }

        public static Value Create<T>(T value)
        {
            if (typeof(T) == typeof(bool)) return new Value(Unsafe.As<T, bool>(ref Unsafe.AsRef(in value)));
            if (typeof(T) == typeof(byte)) return new Value(Unsafe.As<T, byte>(ref Unsafe.AsRef(in value)));
            if (typeof(T) == typeof(int)) return new Value(Unsafe.As<T, int>(ref Unsafe.AsRef(in value)));
            return new Value((object)value);
        }

        public int Kind => _object == BoolFlag ? 1 : _object == ByteFlag ? 2 : _object == IntFlag ? 3 : 4;
        public int Bits => _union.Int32;
        public ulong Wide => _union.UInt64;

        // Read back by value (a copy of the member struct).
        public int Packed { get { PackedColor copy = _union.PackedColor; return copy.Extract(); } }
        public object Object => _object;
        // Read back by value, and through the receiver chain System.Value.TryGetValue uses.
        public int State { get { ColorState copy = _union.ColorState; return copy.Extract(); } }
        public int StateChain => _union.ColorState.Extract();
    }

    public static class Probe
    {
        public static int CreateBoolTrue() { var v = Value.Create(true); return v.Kind * 1000 + v.Bits; }
        public static int CreateBoolFalse() { var v = Value.Create(false); return v.Kind * 1000 + v.Bits; }
        public static int CreateByte() { var v = Value.Create((byte)200); return v.Kind * 1000 + v.Bits; }
        public static int CreateInt() { var v = Value.Create(-123456); return v.Kind * 10 + (v.Bits == -123456 ? 1 : 0); }
        public static int SkippedUnion()
        {
            var v = new Value("tag", 0x123456789AUL);
            return (v.Object is string s && s == "tag" ? 1000 : 0) + (v.Wide == 0x123456789AUL ? 1 : 0) + (v.Bits == 0x3456789A ? 10 : 0);
        }

        public static int PackedColorRoundTrip()
        {
            var v = new Value(new Color(0x12, 0x34, 0x56, 0x78));
            return (v.Packed == 0x12345678 ? 1 : 0) + (v.Bits == 0x12345678 ? 10 : 0) + (v.Wide == 0x12345678UL ? 100 : 0);
        }

        // The three-field member: its fields at their bytes (argb, then two shorts), read back as a copy and in place.
        public static int PackedThreeFields()
        {
            var v = new Value(new Color(0x7f, 0x34, 0x56, 0x78), -300);
            var expected = new ColorState(0x7f345678, -300, -2).Extract();
            return (v.State == expected ? 1 : 0) + (v.StateChain == expected ? 10 : 0) + (v.Bits == 0x7f345678 ? 100 : 0) +
                (v.Wide == 0xfffefed47f345678UL ? 1000 : 0);
        }

        // The union's first eight bytes read as a Point, and a miss for another type.
        public static int PointThroughUnion()
        {
            var v = new Value(new Point(-5, 0x12345));
            bool hit = v.TryGet(out Point p);
            bool miss = v.TryGet(out int other);
            return (hit ? 1 : 0) + (p.X == -5 ? 10 : 0) + (p.Y == 0x12345 ? 100 : 0) + (!miss && other == 0 ? 1000 : 0);
        }

        public static int CreateObject() { var v = Value.Create("text"); return v.Kind * 10 + (v.Object is string s && s == "text" ? 1 : 0); }

        // A bool or byte parameter's address is one cell with the parameter: it starts as the argument, and a write
        // through the reference is the parameter's new value.
        private static int ByteThroughAddress(byte value)
        {
            ref byte cell = ref value;
            cell += 3;
            return value;
        }

        private static int BoolThroughAddress(bool value)
        {
            ref bool cell = ref value;
            bool before = cell;
            cell = !cell;
            return (before ? 10 : 0) + (value ? 1 : 0);
        }

        public static int ByteParameter() => ByteThroughAddress(250) * 1000 + ByteThroughAddress(7);
        public static int BoolParameter() => BoolThroughAddress(true) * 100 + BoolThroughAddress(false);
    }
}
