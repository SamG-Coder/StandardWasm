using System;
using System.Numerics;

namespace StaticVirtualMath
{
    // A user-defined static abstract contract with an implicit and an explicit implementation.
    public interface IScaled<TSelf> where TSelf : IScaled<TSelf>
    {
        static abstract int Scale { get; }
        static abstract TSelf Make(int value);
        static virtual int Twice(int value) => value * 2 * TSelf.Scale;
        int Value { get; }
    }

    public struct Tenths : IScaled<Tenths>
    {
        private readonly int value;
        public Tenths(int value) { this.value = value; }
        public static int Scale => 10;
        public static Tenths Make(int value) => new Tenths(value * Scale);
        public int Value => value;
    }

    public struct Halves : IScaled<Halves>
    {
        private readonly int value;
        public Halves(int value) { this.value = value; }
        static int IScaled<Halves>.Scale => 2;
        static Halves IScaled<Halves>.Make(int value) => new Halves(value * 2);
        // Overrides the static virtual default.
        static int IScaled<Halves>.Twice(int value) => value + 1000;
        public int Value => value;
    }

    // A derived interface re-implements the static virtual default, which is more specific than
    // IScaled's own default for any type that implements it (ECMA-335 II.12.2).
    public interface IScaledTwice<TSelf> : IScaled<TSelf> where TSelf : IScaledTwice<TSelf>
    {
        static int IScaled<TSelf>.Twice(int value) => value * 4;
    }

    public struct Quarters : IScaledTwice<Quarters>
    {
        private readonly int value;
        public Quarters(int value) { this.value = value; }
        public static int Scale => 4;
        public static Quarters Make(int value) => new Quarters(value * 4);
        public int Value => value;
    }

    // Each kernel calls generic math on a closed type argument; the compiler must select the
    // closed type's own implementation (explicit, implicit or the interface default).
    public static class Kernels
    {
        private static T Smaller<T>(T left, T right) where T : INumber<T> => T.Min(left, right);
        private static T Larger<T>(T left, T right) where T : INumber<T> => T.Max(left, right);
        private static T Top<T>() where T : IMinMaxValue<T> => T.MaxValue;
        private static T Bottom<T>() where T : IMinMaxValue<T> => T.MinValue;
        private static T Sum<T>(T left, T right) where T : IAdditionOperators<T, T, T> => left + right;
        private static bool Less<T>(T left, T right) where T : IComparisonOperators<T, T, bool> => left < right;
        private static T One<T>() where T : INumberBase<T> => T.One;

        // The SearchValues.TryGetSingleRange<T> shape: the lowest and highest of a span of values,
        // starting from T.MaxValue and T.MinValue.
        private static T Lowest<T>(T[] values) where T : INumber<T>, IMinMaxValue<T>
        {
            T min = T.MaxValue;
            foreach (T value in values) min = T.Min(min, value);
            return min;
        }

        private static T Highest<T>(T[] values) where T : INumber<T>, IMinMaxValue<T>
        {
            T max = T.MinValue;
            foreach (T value in values) max = T.Max(max, value);
            return max;
        }

        private static int Scaled<T>(int value) where T : IScaled<T> => T.Make(value).Value + T.Scale;
        private static int Doubled<T>(int value) where T : IScaled<T> => T.Twice(value);

        public static int CharMin() => Smaller('q', 'c');
        public static int CharMax() => Larger('q', 'c');
        public static int CharMaxValue() => Top<char>();
        public static int CharMinValue() => Bottom<char>();
        public static int CharRange()
        {
            char[] values = { 'm', 'a', 'z', 'k' };
            return Highest(values) - Lowest(values);
        }

        public static int EmptyCharRange() => Highest(new char[0]) - Lowest(new char[0]);
        public static int IntMin() => Smaller(-7, 3);
        public static int IntMaxValue() => Top<int>();
        public static int IntSum() => Sum(40, 2);
        public static int UIntLess() => Less(0x80000000u, 1u) ? 1 : 0;
        public static int UIntMax() => (int)Larger(0x80000000u, 1u);
        public static int ByteOne() => One<byte>();
        public static int IntRange()
        {
            int[] values = { 5, -3, 12, 0 };
            return Highest(values) - Lowest(values);
        }
        public static int ImplicitScaled() => Scaled<Tenths>(4);
        public static int ExplicitScaled() => Scaled<Halves>(4);
        public static int DefaultVirtual() => Doubled<Tenths>(3);
        public static int OverriddenVirtual() => Doubled<Halves>(3);
        // Diagnosed (-2): the most specific default is in a derived interface, which this
        // compiler does not yet select.
        public static int RejectMoreSpecificDefault() => Doubled<Quarters>(3);
    }
}
