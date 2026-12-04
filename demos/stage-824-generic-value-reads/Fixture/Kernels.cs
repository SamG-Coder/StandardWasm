using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace GenericValueReadsFixture
{
    [StructLayout(LayoutKind.Explicit)]
    public struct Union
    {
        [FieldOffset(0)] public bool Boolean;
        [FieldOffset(0)] public byte Byte;
        [FieldOffset(0)] public int Int32;
        [FieldOffset(0)] public long Int64;
        [FieldOffset(0)] public double Double;
        [FieldOffset(0)] public Point Point;
    }

    public struct Point { public int X, Y; public Point(int x, int y) { X = x; Y = y; } }

    public static class TypeFlags
    {
        private static readonly object s_boolean = new object(), s_byte = new object(), s_int32 = new object(),
            s_int64 = new object(), s_double = new object(), s_point = new object();
        public static object Boolean => s_boolean;
        public static object Byte => s_byte;
        public static object Int32 => s_int32;
        public static object Int64 => s_int64;
        public static object Double => s_double;
        public static object Point => s_point;
    }

    // The shape of System.Private.Windows.Core's System.Value (WinForms PropertyStore): GetValue<T> calls
    // TryGetValue<T>(out T) on its own readonly `this`, with T the caller's method type argument, and TryGetValue
    // picks its branch with `typeof(T) == typeof(X)` and reads the union through Unsafe.As.
    public readonly struct Value
    {
        private readonly object _object;
        private readonly Union _union;

        public Value(bool value) { _object = TypeFlags.Boolean; _union = default; _union.Boolean = value; }
        public Value(byte value) { _object = TypeFlags.Byte; _union = default; _union.Byte = value; }
        public Value(int value) { _object = TypeFlags.Int32; _union = default; _union.Int32 = value; }
        public Value(long value) { _object = TypeFlags.Int64; _union = default; _union.Int64 = value; }
        public Value(double value) { _object = TypeFlags.Double; _union = default; _union.Double = value; }
        public Value(Point value) { _object = TypeFlags.Point; _union = default; _union.Point = value; }
        public Value(object value) { _object = value; _union = default; }

        public Type Type => _object == null ? null : _object == TypeFlags.Boolean ? typeof(bool) : _object == TypeFlags.Byte ? typeof(byte)
            : _object == TypeFlags.Int32 ? typeof(int) : _object == TypeFlags.Int64 ? typeof(long) : _object == TypeFlags.Point ? typeof(Point)
            : _object.GetType();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGetValue<T>(out T value)
        {
            bool success;
            if (_object == null) { value = default; success = false; }
            else if (typeof(T) == typeof(bool) && _object == TypeFlags.Boolean)
            {
                bool result = _union.Boolean;
                value = Unsafe.As<bool, T>(ref Unsafe.AsRef(in result));
                success = true;
            }
            else if (typeof(T) == typeof(byte) && _object == TypeFlags.Byte)
            {
                byte result = _union.Byte;
                value = Unsafe.As<byte, T>(ref Unsafe.AsRef(in result));
                success = true;
            }
            else if (typeof(T) == typeof(int) && _object == TypeFlags.Int32)
            {
                int result = _union.Int32;
                value = Unsafe.As<int, T>(ref Unsafe.AsRef(in result));
                success = true;
            }
            else if (typeof(T) == typeof(long) && _object == TypeFlags.Int64)
            {
                long result = _union.Int64;
                value = Unsafe.As<long, T>(ref Unsafe.AsRef(in result));
                success = true;
            }
            else if (typeof(T) == typeof(double) && _object == TypeFlags.Double)
            {
                double result = _union.Double;
                value = Unsafe.As<double, T>(ref Unsafe.AsRef(in result));
                success = true;
            }
            else if (typeof(T) == typeof(Point) && _object == TypeFlags.Point)
            {
                value = Unsafe.As<Union, T>(ref Unsafe.AsRef(in _union));
                success = true;
            }
            else if (_object is T t) { value = t; success = true; }
            else { value = default; success = false; }
            return success;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T GetValue<T>()
        {
            if (!TryGetValue(out T value)) ThrowInvalidCast(Type, typeof(T));
            return value;
        }

        private static void ThrowInvalidCast(Type from, Type to) =>
            throw new InvalidCastException();
    }

    // WinForms' PropertyStore: a Dictionary<int, Value> read through GetValueOrDefault<T>.
    public sealed class PropertyStore
    {
        private readonly Dictionary<int, Value> _values = new Dictionary<int, Value>();
        public void AddValue<T>(int key, Value value) => _values[key] = value;
        public T GetValueOrDefault<T>(int key, T defaultValue = default) =>
            _values.TryGetValue(key, out Value value) ? value.GetValue<T>() : defaultValue;
        public bool TryGetValue<T>(int key, out T value)
        {
            if (_values.TryGetValue(key, out Value found)) return found.TryGetValue(out value);
            value = default;
            return false;
        }
    }

    // Stage 824 (#232, swarm G4; System.Value.GetValue<bool> @IL_0003 on the Stage 852 paint path, from the Control
    // constructor's PropertyStore read in AdjustWindowRectExForControlDpi).
    public static class Kernels
    {
        public static int BooleanRead()
        {
            var store = new PropertyStore();
            store.AddValue<bool>(1, new Value(true));
            store.AddValue<bool>(2, new Value(false));
            return (store.GetValueOrDefault<bool>(1) ? 1 : 0) + (store.GetValueOrDefault<bool>(2) ? 10 : 0)
                + (store.GetValueOrDefault<bool>(3, true) ? 100 : 0);
        }

        public static int ScalarReads()
        {
            var store = new PropertyStore();
            store.AddValue<int>(1, new Value(96));
            store.AddValue<long>(3, new Value(1L << 40));
            return store.GetValueOrDefault<int>(1) + (int)(store.GetValueOrDefault<long>(3) >> 30)
                + store.GetValueOrDefault<int>(9, -7);
        }

        public static int DoubleRead()
        {
            var store = new PropertyStore();
            store.AddValue<double>(1, new Value(1.5));
            double scale = store.GetValueOrDefault<double>(1), missing = store.GetValueOrDefault<double>(2, 0.25);
            return (int)(scale * 100) + (int)(missing * 1000) + (store.TryGetValue(1, out double again) && again == 1.5 ? 10000 : 0);
        }

        public static int PointRead()
        {
            var store = new PropertyStore();
            store.AddValue<Point>(1, new Value(new Point(3, 4)));
            Point point = store.GetValueOrDefault<Point>(1);
            return point.X * 10 + point.Y;
        }

        public static int ObjectRead()
        {
            var store = new PropertyStore();
            store.AddValue<string>(1, new Value((object)"dpi"));
            return store.GetValueOrDefault<string>(1).Length + (store.GetValueOrDefault<string>(2) == null ? 10 : 0);
        }

        public static int DirectGetValue()
        {
            var value = new Value(true);
            return (value.GetValue<bool>() ? 1 : 0) + new Value(41).GetValue<int>();
        }

        public static int TryReads()
        {
            var store = new PropertyStore();
            store.AddValue<bool>(1, new Value(true));
            store.AddValue<int>(2, new Value(5));
            int total = 0;
            if (store.TryGetValue(1, out bool flag) && flag) total += 1;
            if (store.TryGetValue(2, out int number)) total += number * 10;
            if (!store.TryGetValue(2, out bool wrong)) total += 100;
            if (!store.TryGetValue(3, out int missing) && missing == 0) total += 1000;
            return total;
        }

        public static int MismatchThrows()
        {
            var value = new Value(7);
            try { value.GetValue<bool>(); return 0; }
            catch (InvalidCastException) { return 1; }
        }
    }
}
