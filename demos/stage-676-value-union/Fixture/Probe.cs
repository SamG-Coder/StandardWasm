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
    }

    public readonly struct Value
    {
        private static readonly object BoolFlag = new object(), ByteFlag = new object(), IntFlag = new object();
        private readonly object _object;
        private readonly Union _union;

        public Value(bool value) { _object = BoolFlag; _union = default; _union.Boolean = value; }
        public Value(byte value) { _object = ByteFlag; _union = default; _union.Byte = value; }
        public Value(int value) { _object = IntFlag; _union = default; _union.Int32 = value; }
        public Value(object value) { _object = value; _union = default; }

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
        public object Object => _object;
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
