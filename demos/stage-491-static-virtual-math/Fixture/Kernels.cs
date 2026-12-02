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

    // The Number.TryParseBinaryIntegerHexOrBinaryNumberStyle<TChar, TInteger, TParser> shape: a
    // generic parser struct, closed over the integer type, supplies static abstract members.
    public interface IDigitParser<TInteger> where TInteger : INumber<TInteger>
    {
        static abstract bool IsValidChar(char c);
        static abstract TInteger FromChar(char c);
        static abstract int MaxDigits { get; }
        // A generic static abstract method, reached through a MethodSpec.
        static abstract int Count<TItem>(TItem[] items) where TItem : struct;
    }

    public readonly struct DecimalParser<TInteger> : IDigitParser<TInteger> where TInteger : INumber<TInteger>
    {
        public static bool IsValidChar(char c) => c >= '0' && c <= '9';
        public static TInteger FromChar(char c)
        {
            TInteger value = TInteger.Zero;
            for (int i = '0'; i < c; i++) value += TInteger.One;
            return value;
        }
        public static int MaxDigits => 9;
        public static int Count<TItem>(TItem[] items) where TItem : struct => items.Length * 2 + 1;
    }

    public readonly struct OctalParser<TInteger> : IDigitParser<TInteger> where TInteger : INumber<TInteger>
    {
        static bool IDigitParser<TInteger>.IsValidChar(char c) => c >= '0' && c <= '7';
        static TInteger IDigitParser<TInteger>.FromChar(char c) => DecimalParser<TInteger>.FromChar(c);
        static int IDigitParser<TInteger>.MaxDigits => 10;
        static int IDigitParser<TInteger>.Count<TItem>(TItem[] items) => items.Length * 100;
    }

    // The Number.UInt32ToDecChars<TChar> shape (TChar = char or byte through CoreLib's internal
    // IUtfChar<TSelf>): overloaded static abstract CastFrom slots, written through a TChar*.
    public interface IUnitChar<TSelf> where TSelf : unmanaged, IUnitChar<TSelf>
    {
        static abstract TSelf CastFrom(byte value);
        static abstract TSelf CastFrom(char value);
        static abstract TSelf CastFrom(int value);
        static abstract TSelf CastFrom(uint value);
        static abstract TSelf CastFrom(ulong value);
        static abstract uint CastToUInt32(TSelf value);
    }

    public readonly struct Utf16Unit : IUnitChar<Utf16Unit>
    {
        private readonly char value;
        private Utf16Unit(char value) { this.value = value; }
        static Utf16Unit IUnitChar<Utf16Unit>.CastFrom(byte value) => new Utf16Unit((char)value);
        static Utf16Unit IUnitChar<Utf16Unit>.CastFrom(char value) => new Utf16Unit(value);
        static Utf16Unit IUnitChar<Utf16Unit>.CastFrom(int value) => new Utf16Unit((char)value);
        static Utf16Unit IUnitChar<Utf16Unit>.CastFrom(uint value) => new Utf16Unit((char)value);
        static Utf16Unit IUnitChar<Utf16Unit>.CastFrom(ulong value) => new Utf16Unit((char)value);
        static uint IUnitChar<Utf16Unit>.CastToUInt32(Utf16Unit value) => value.value;
    }

    public readonly struct Utf8Unit : IUnitChar<Utf8Unit>
    {
        private readonly byte value;
        private Utf8Unit(byte value) { this.value = value; }
        static Utf8Unit IUnitChar<Utf8Unit>.CastFrom(byte value) => new Utf8Unit(value);
        static Utf8Unit IUnitChar<Utf8Unit>.CastFrom(char value) => new Utf8Unit((byte)value);
        static Utf8Unit IUnitChar<Utf8Unit>.CastFrom(int value) => new Utf8Unit((byte)value);
        static Utf8Unit IUnitChar<Utf8Unit>.CastFrom(uint value) => new Utf8Unit((byte)value);
        static Utf8Unit IUnitChar<Utf8Unit>.CastFrom(ulong value) => new Utf8Unit((byte)value);
        static uint IUnitChar<Utf8Unit>.CastToUInt32(Utf8Unit value) => value.value;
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

        // Returns -1 for an invalid digit or too many digits.
        private static TInteger Parse<TInteger, TParser>(string text, TInteger radix, TInteger invalid)
            where TInteger : INumber<TInteger> where TParser : struct, IDigitParser<TInteger>
        {
            if (text.Length > TParser.MaxDigits) return invalid;
            TInteger result = TInteger.Zero;
            foreach (char c in text)
            {
                if (!TParser.IsValidChar(c)) return invalid;
                result = result * radix + TParser.FromChar(c);
            }
            return result;
        }

        private static int Plain<T>(int value) => value + 1;
        private static int Digits<TParser>() where TParser : struct, IDigitParser<int> => TParser.MaxDigits;
        public static int GenericStructTypeArgument() => Plain<DecimalParser<int>>(4);
        public static int GenericStructStaticAbstract() => Digits<DecimalParser<int>>();
        private static int CountItems<TParser, TItem>(TItem[] items) where TParser : struct, IDigitParser<int> where TItem : struct =>
            TParser.Count(items);

        // CoreLib's INumberBase<TSelf>.CreateTruncating<TOther>: a generic static abstract method
        // whose Int32 body calls TOther.TryConvertToTruncating<int>(value, out result).
        private static TInteger Truncate<TInteger>(uint value) where TInteger : INumberBase<TInteger> =>
            TInteger.CreateTruncating(value);
        public static int CreateTruncatingInt() => Truncate<int>(0xfffffff0u);
        public static int CreateTruncatingShort() => Truncate<short>(0x12345u);
        // Writes the decimal digits of value backwards from end, as UInt32ToDecChars does through a
        // TChar*. CoreLib's TChar is char or byte; a library cannot implement the internal IUtfChar
        // on them, so the units here are wrapper structs in an array (struct loads through native
        // pointers are a separate capability).
        private static int DecimalDigits<TChar>(TChar[] buffer, int end, uint value) where TChar : unmanaged, IUnitChar<TChar>
        {
            do
            {
                uint digit = value % 10;
                value /= 10;
                buffer[--end] = TChar.CastFrom(digit + '0');
            }
            while (value != 0);
            return end;
        }

        // Reads the units back as a number with a digit-count marker.
        private static int Digits<TChar>(uint value) where TChar : unmanaged, IUnitChar<TChar>
        {
            var buffer = new TChar[12];
            int start = DecimalDigits(buffer, buffer.Length, value);
            int result = 0;
            for (int i = start; i < buffer.Length; i++) result = result * 10 + (int)(TChar.CastToUInt32(buffer[i]) - '0');
            return result * 100 + (buffer.Length - start);
        }

        // CoreLib's own UInt32ToDecChars<char> (IL 0x6D: constrained. TChar call IUtfChar<TChar>.CastFrom).
        public static int CoreUInt32ToString()
        {
            string text = 4096001u.ToString();
            int sum = 0;
            foreach (char c in text) sum = sum * 3 + (c - '0');
            return sum * 10 + text.Length;
        }
        public static int Utf16DecimalDigits() => Digits<Utf16Unit>(4096001u);
        public static int Utf8DecimalDigits() => Digits<Utf8Unit>(70707u);
        public static int ZeroDigits() => Digits<Utf8Unit>(0u);
        public static int GenericStaticMethodImplicit() => CountItems<DecimalParser<int>, int>(new[] { 1, 2, 1, 3 });
        public static int GenericStaticMethodExplicit() => CountItems<OctalParser<int>, long>(new long[] { 1, 2 });
        // Narrow out-locals: Number.ParseBinaryInteger<char, short> passes `out TInteger` for a
        // short local. The local lives in a packed 16-bit cell and must read back sign-extended.
        private static bool Negate<TInteger>(TInteger input, out TInteger result) where TInteger : INumber<TInteger>
        {
            result = TInteger.Zero - input;
            return result < TInteger.Zero;
        }

        private static void WriteShort(out short value) => value = -5;

        public static int ShortOutLocal()
        {
            short value;
            bool negative = Negate<short>(1234, out value);
            return negative ? value : 0;
        }

        public static int ShortOutWraps()
        {
            short value;
            Negate<short>(short.MinValue, out value);
            value++;
            return value;
        }

        public static int PlainShortOut()
        {
            short value;
            WriteShort(out value);
            return value * 3;
        }
        public static int ParseDecimalInt() => Parse<int, DecimalParser<int>>("4096", 10, -1);
        public static int ParseOctalInt() => Parse<int, OctalParser<int>>("777", 8, -1);
        public static int ParseOctalRejectsNine() => Parse<int, OctalParser<int>>("79", 8, -1);
        public static int ParseDecimalLong() => (int)(Parse<long, DecimalParser<long>>("123456789", 10L, -1L) % 100000);
        public static int ParseTooLong() => Parse<int, DecimalParser<int>>("1234567890", 10, -1);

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
