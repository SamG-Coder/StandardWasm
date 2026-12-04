using System;
using System.Collections.Generic;

namespace EnumHashEqualityFixture
{
    public enum Mode { A, B, C }
    public enum Flags : uint { None = 0, High = 0xFFFF_FFFE }
    public enum Wide : long { Low = 1, High = 0x1_0000_0002, Negative = -7 }

    // Generic CoreLib collections reach an enum T through `constrained. T callvirt Object::GetHashCode()` and
    // `x.Equals((object)y)` (Dictionary<TKey,TValue>.TryInsert, ObjectEqualityComparer<T>, RuntimeHelpers.EnumEquals<T>).
    public static class Kernels
    {
        private static int Hash<T>(T value) where T : struct => value.GetHashCode();
        private static bool Same<T>(T x, T y) where T : struct => x.Equals((object)y);

        public static int IntEnumHash() => Hash(Mode.C) * 100 + Hash((Mode)(-5)) + 1000;
        public static int UIntEnumHash() => Hash(Flags.High);
        public static int LongEnumHash() => Hash(Wide.High) * 10 + Hash(Wide.Low) + Hash(Wide.Negative) * 1000;
        public static int SameEnumValues() => (Same(Mode.B, Mode.B) ? 1 : 0) + (Same(Mode.A, Mode.B) ? 10 : 0) +
            (Same(Wide.High, Wide.High) ? 100 : 0) + (Same(Wide.Low, Wide.High) ? 1000 : 0);
        public static int DefaultComparerEquals() =>
            (EqualityComparer<Mode>.Default.Equals(Mode.B, Mode.B) ? 1 : 0) + (EqualityComparer<Mode>.Default.Equals(Mode.A, Mode.B) ? 10 : 0) +
            (EqualityComparer<Wide>.Default.Equals(Wide.Negative, Wide.Negative) ? 100 : 0);
        public static int DefaultComparerHash() =>
            EqualityComparer<Mode>.Default.GetHashCode(Mode.C) + EqualityComparer<Wide>.Default.GetHashCode(Wide.High) * 10;
    }
}
