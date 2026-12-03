using System;
using System.Collections.Generic; // KeyValuePair

namespace GenericDefaults
{
    public struct Pair
    {
        public int Left;
        public int Right;
    }

    // `default(T)` in generic code compiles to `ldloca t; initobj !!0` (or !0). CoreLib does this in
    // SpanHelpers.Contains/IndexOf/Replace (`default(T) != null`), AsyncLocal<T>.Value and
    // ThrowHelper.IfNullAndNullsAreIllegalThenThrow. The cases instantiate it with primitive, reference,
    // struct and nullable arguments.
    public static class Probe
    {
        private static T Default<T>() => default!;

        // SpanHelpers' test: is T a value type (or is the value non-null)?
        private static bool CanBeNull<T>(T value) => default(T) == null && value is null;

        private sealed class Holder<T>
        {
            private object? _value;
            public void Set(T value) => _value = value;
            public T Get() => _value is null ? default! : (T)_value;
        }

        public static int DefaultInt() => Default<int>() + 7;

        public static int DefaultString() => Default<string>() is null ? 1 : 0;

        public static int DefaultStruct()
        {
            Pair pair = Default<Pair>();
            return pair.Left * 10 + pair.Right + 3;
        }

        public static int DefaultNullable() => Default<int?>().HasValue ? 1 : 2;

        public static int DefaultByte() => (int)Default<byte>() + 5;

        public static int BoxByte() => CanBeNull<byte>(default!) ? 1 : 2;

        public static int DefaultBool() => Default<bool>() ? 1 : 2;

        public static int BoxBool() => CanBeNull<bool>(default!) ? 1 : 2;

        public static int DefaultChar() => (int)Default<char>() + 5;

        public static int BoxChar() => CanBeNull<char>(default!) ? 1 : 2;

        public static int DefaultShort() => (int)Default<short>() + 5;

        public static int BoxShort() => CanBeNull<short>(default!) ? 1 : 2;

        public static int DefaultLong() => (int)Default<long>() + 5;

        public static int BoxLong() => CanBeNull<long>(default!) ? 1 : 2;

        public static int DefaultDouble() => (int)Default<double>() + 5;

        public static int BoxDouble() => CanBeNull<double>(default!) ? 1 : 2;

        public static int DefaultNativeInt() => (int)Default<nint>() + 5;

        public static int BoxNativeInt() => CanBeNull<nint>(default!) ? 1 : 2;

        public static int DefaultEnum() => (int)Default<DayOfWeek>() + 5;

        public static int BoxEnum() => CanBeNull<DayOfWeek>(default!) ? 1 : 2;

        public static int DefaultObject() => Default<object>() is null ? 1 : 2;

        public static int BoxObject() => CanBeNull<object>(default!) ? 1 : 2;

        public static int DefaultInterface() => Default<IComparable>() is null ? 1 : 2;

        public static int BoxInterface() => CanBeNull<IComparable>(default!) ? 1 : 2;

        public static int DefaultArray() => Default<int[]>() is null ? 1 : 2;

        public static int BoxArray() => CanBeNull<int[]>(default!) ? 1 : 2;

        public static int DefaultClass() => Default<Version>() is null ? 1 : 2;

        public static int BoxClass() => CanBeNull<Version>(default!) ? 1 : 2;

        public static int DefaultKeyValue() => Default<KeyValuePair<int, string>>().Key + (Default<KeyValuePair<int, string>>().Value is null ? 1 : 2);

        public static int BoxKeyValue() => CanBeNull<KeyValuePair<int, string>>(default!) ? 1 : 2;

        public static int DefaultRange() => Default<Range>().Start.Value + 3;

        public static int BoxRange() => CanBeNull<Range>(default!) ? 1 : 2;

        public static int NullTests() =>
            (CanBeNull<string>(null!) ? 1 : 0) + (CanBeNull<int>(0) ? 10 : 0) + (CanBeNull<int?>(null) ? 100 : 0);

        public static int HolderValues()
        {
            var numbers = new Holder<int>();
            int before = numbers.Get();
            numbers.Set(5);
            var texts = new Holder<string>();
            return before + numbers.Get() * 10 + (texts.Get() is null ? 100 : 0);
        }
    }
}
