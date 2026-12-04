using System;
using System.Collections.Generic;

namespace StringInterfaceReceiversFixture
{
    // Stage 784 (#232, swarm G4). A string reaches an interface call site through a cast from Object
    // (AppContextConfigHelper.GetInt16Config's `data is IConvertible convertible`) or through C#'s implicit reference
    // conversion, which leaves no cast in the IL (`IEquatable<string> e = "ab"`). Every call below dispatches on
    // String's own implementation of the interface method.
    public static class Kernels
    {
        // GetInt16Config's shape: configuration data are strings, tested as IConvertible.
        private static int Convertible(object data, int fallback) =>
            data is IConvertible convertible ? (int)convertible.GetTypeCode() : fallback;

        public static int ConfigurationTypeCode() => Convertible("123", -1) * 100 + Convertible(null, 7);

        public static int ConvertibleBoolean() { object data = "True"; return ((IConvertible)data).ToBoolean(null) ? 1 : 0; }

        public static int ConvertibleChar() { object data = "Q"; return ((IConvertible)data).ToChar(null); }

        public static int ConvertibleString() { object data = "abcd"; return ((IConvertible)data).ToString(null).Length; }

        public static int EquatableString() { IEquatable<string> text = "ab"; return text.Equals(string.Concat("a", "b")) ? 1 : 0; }

        public static int EnumeratedChars()
        {
            IEnumerable<char> chars = "abc";
            int sum = 0;
            foreach (char c in chars) sum = sum * 1000 + c;
            return sum;
        }

        // The same site also serves an int box and a class, so the String arm sits beside the other arms.
        private sealed class Parity : IConvertible
        {
            public TypeCode GetTypeCode() => TypeCode.Object;
            public bool ToBoolean(IFormatProvider provider) => true;
            public byte ToByte(IFormatProvider provider) => 0;
            public char ToChar(IFormatProvider provider) => 'P';
            public DateTime ToDateTime(IFormatProvider provider) => default(DateTime);
            public decimal ToDecimal(IFormatProvider provider) => 0;
            public double ToDouble(IFormatProvider provider) => 0;
            public short ToInt16(IFormatProvider provider) => 0;
            public int ToInt32(IFormatProvider provider) => 0;
            public long ToInt64(IFormatProvider provider) => 0;
            public sbyte ToSByte(IFormatProvider provider) => 0;
            public float ToSingle(IFormatProvider provider) => 0;
            public string ToString(IFormatProvider provider) => "parity";
            public object ToType(Type conversionType, IFormatProvider provider) => null;
            public ushort ToUInt16(IFormatProvider provider) => 0;
            public uint ToUInt32(IFormatProvider provider) => 0;
            public ulong ToUInt64(IFormatProvider provider) => 0;
        }

        public static int MixedReceivers()
        {
            object[] values = { "s", 5, new Parity() };
            int result = 0;
            foreach (object value in values) result = result * 100 + (int)((IConvertible)value).GetTypeCode();
            return result;
        }
    }
}
